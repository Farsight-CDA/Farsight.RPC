using EtherSharp.RPC.Middlewares;
using Farsight.Chains;
using Farsight.Rpc.Sdk.Client;
using Farsight.Rpc.Types.Evm;
using static Farsight.Rpc.Sdk.Client.IFarsightRpcClient;

namespace Farsight.Rpc.Sdk.Evm;

// One set of registrations and provider budgets for the lifetime of the active API key.
internal sealed class ApiKeyEvmRpcs(IFarsightRpcClient client, string apiKey, Lock sync)
{
    private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
    private readonly Dictionary<(Guid Provider, int Limit), RatelimitMiddleware> _rateLimiters = [];
    private readonly List<Task> _closing = [];
    private Task? _loading;
    private GetEvmRpcsResult.Success _config = null!;

    public EvmRpcErrorClassifier Classifier { get; private set; } = null!;
    public Dictionary<FallbackEvmRpcTransport, Task<FallbackRpcEndpoints>> Transports { get; } = [];
    public CancellationToken Lifetime => _lifetime.Token;

    public async Task<FallbackRpcEndpoints> StartAsync(FallbackEvmRpcTransport transport, CancellationToken ct)
    {
        // A caller can cancel its own startup without cancelling the other tags' lookup.
        await (_loading ??= LoadAsync()).WaitAsync(ct);
        lock(sync)
        {
            ct.ThrowIfCancellationRequested();
            return transport.CreateEndpoints(this, _config.Rpcs.GetValueOrDefault(transport.Chain, []));
        }
    }

    private async Task LoadAsync()
    {
        _config = RequireSuccess(await client.GetEvmRpcsAsync(apiKey, cancellationToken: _lifetime.Token));
        Classifier = new EvmRpcErrorClassifier(_config.ErrorGroups);
    }

    private static GetEvmRpcsResult.Success RequireSuccess(GetEvmRpcsResult result)
        => result as GetEvmRpcsResult.Success ?? throw new InvalidOperationException("The Farsight RPC API key was rejected.");

    public RatelimitMiddleware GetRateLimiter(EvmRpcEndpoint endpoint)
    {
        var key = (endpoint.Provider.Id, endpoint.Provider.RateLimit);
        if(!_rateLimiters.TryGetValue(key, out var limiter))
        {
            limiter = new RatelimitMiddleware(TimeSpan.FromSeconds(1), key.RateLimit);
            _rateLimiters.Add(key, limiter);
        }

        return limiter;
    }

    public async Task RefreshAsync()
    {
        var result = await client.GetEvmRpcsAsync(apiKey, _config.ETag, Lifetime);
        if(result is GetEvmRpcsResult.NotModified)
        {
            return;
        }

        var next = RequireSuccess(result);
        bool rulesChanged = _config.ErrorGroups.Length != next.ErrorGroups.Length
            || !_config.ErrorGroups.Zip(next.ErrorGroups).All(static pair => pair.First.Action == pair.Second.Action
                && pair.First.Errors.SequenceEqual(pair.Second.Errors));
        var classifier = rulesChanged ? new EvmRpcErrorClassifier(next.ErrorGroups) : Classifier;
        FallbackEvmRpcTransport[] changed;
        lock(sync)
        {
            Lifetime.ThrowIfCancellationRequested();
            changed = [.. Transports.Keys.GroupBy(static t => t.Chain)
                .Where(group => HasChanged(group.Key))
                .SelectMany(static group => group)];

            // Validate every affected tag before advancing the ETag or replacing any transport.
            // Connectivity is independent of configuration validity.
            foreach(var transport in changed)
            {
                transport.ValidateTag(next.Rpcs.GetValueOrDefault(transport.Chain, []));
            }

            _config = next;
            Classifier = classifier;
            foreach(var transport in changed)
            {
                var previous = Transports[transport];
                Transports[transport] = StartAsync(transport, Lifetime);
                _ = CloseAsync(previous);
            }

            PruneRateLimiters();
        }

        foreach(var transport in changed)
        {
            transport.UpdateConnection();
        }

        bool HasChanged(EvmChainMetadata chain)
        {
            var current = _config.Rpcs.GetValueOrDefault(chain, []);
            var endpoints = next.Rpcs.GetValueOrDefault(chain, []);
            return current.Length != endpoints.Length
                || !current.Zip(endpoints).All(static pair => pair.First.Id == pair.Second.Id
                    && pair.First.Address.OriginalString == pair.Second.Address.OriginalString
                    && pair.First.Order == pair.Second.Order && pair.First.Provider == pair.Second.Provider
                    && pair.First.Tags.SequenceEqual(pair.Second.Tags));
        }
    }

    private void PruneRateLimiters()
    {
        Task? drained = null;
        foreach(var (key, limiter) in _rateLimiters)
        {
            if(_config.Providers.Any(p => p.Id == key.Provider && p.RateLimit == key.Limit))
            {
                continue;
            }

            _ = _rateLimiters.Remove(key);
            _closing.Add(DisposeAfterAsync(limiter, drained ??= Task.WhenAll(_closing)));
        }
    }

    // A changed limit can still be in use by requests from several earlier refreshes.
    private static async Task DisposeAfterAsync(RatelimitMiddleware limiter, Task drained)
    {
        using(limiter)
        {
            await drained;
        }
    }

    public Task CloseAsync(Task<FallbackRpcEndpoints> endpoints)
    {
        _closing.RemoveAll(static task => task.IsCompleted);
        var close = DisposeEndpointsAsync(endpoints);
        _closing.Add(close);
        return close;
    }

    private static async Task DisposeEndpointsAsync(Task<FallbackRpcEndpoints> endpoints)
    {
        // A missing tag has no endpoints to dispose.
        await ((Task) endpoints).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if(endpoints.IsCompletedSuccessfully)
        {
            await endpoints.Result.DisposeAsync();
        }
    }

    public async Task StopAsync(Task refreshLoop)
    {
        _lifetime.Cancel();
        try
        {
            await (_loading ?? Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await refreshLoop;
            await Task.WhenAll(_closing.Concat(Transports.Values.Select(DisposeEndpointsAsync)));
        }
        finally
        {
            _lifetime.Dispose();
            foreach(var rateLimiter in _rateLimiters.Values)
            {
                rateLimiter.Dispose();
            }
        }
    }
}
