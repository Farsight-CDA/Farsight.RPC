using Farsight.Rpc.Sdk.Client;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Sdk.Evm;

// One pool per API key. Registrations share the initial lookup, then connect independently.
internal sealed partial class EvmRpcPool(
    IFarsightRpcClient client, string apiKey, TimeSpan? interval, ILogger? logger, CancellationToken stopping
)
{
    private readonly Lock _lock = new Lock();
    private ApiKeyEvmRpcs? _current;
    private PeriodicTimer? _timer;
    private Task _refreshLoop = Task.CompletedTask;
    private Task _closing = Task.CompletedTask;

    public CancellationToken Stopping => stopping;

    public FallbackRpcEndpoint? GetSubscription(FallbackEvmRpcTransport transport)
    {
        lock(_lock)
        {
            return _current?.Transports.GetValueOrDefault(transport) is { IsCompletedSuccessfully: true } ready
                ? ready.Result.Subscription
                : null;
        }
    }

    public (FallbackRpcEndpoints Endpoints, EvmRpcRetryPolicy RetryPolicy) Acquire(FallbackEvmRpcTransport transport)
    {
        lock(_lock)
        {
            ObjectDisposedException.ThrowIf(stopping.IsCancellationRequested || transport.Disposed.IsCancellationRequested, transport);
            if(_current?.Transports.GetValueOrDefault(transport) is not { IsCompleted: true } ready)
            {
                throw new InvalidOperationException("The transport is not initialized.");
            }

            var endpoints = ready.GetAwaiter().GetResult();
            var retryPolicy = transport.GetRetryPolicy(_current.Classifier);
            endpoints.AddReference();
            return (endpoints, retryPolicy);
        }
    }

    public async ValueTask RegisterAsync(FallbackEvmRpcTransport transport, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct, stopping, transport.Disposed);
        Task<FallbackRpcEndpoints> ready;
        bool added;
        lock(_lock)
        {
            cts.Token.ThrowIfCancellationRequested();
            _current ??= new ApiKeyEvmRpcs(client, apiKey, _lock);
            added = !_current.Transports.TryGetValue(transport, out ready!);
            if(added)
            {
                ready = _current.StartAsync(transport, cts.Token);
                _current.Transports.Add(transport, ready);
            }
        }

        try
        {
            await ready.WaitAsync(cts.Token);
            lock(_lock)
            {
                // Refresh can replace an unreachable endpoint while this transport is starting.
                if(_timer is null && interval is { } period && _current?.Transports.ContainsKey(transport) == true)
                {
                    _timer = new PeriodicTimer(period);
                    _refreshLoop = RunAsync(_timer, _current);
                }
            }

            await WaitForEndpointAsync(transport, ready, cts.Token).WaitAsync(timeout, cts.Token);
        }
        catch
        {
            // A timeout stops WaitAsync, so cancel the underlying wait as well.
            cts.Cancel();
            if(added)
            {
                await UnregisterAsync(transport);
            }

            throw;
        }

        transport.UpdateConnection();
    }

    private async Task WaitForEndpointAsync(FallbackEvmRpcTransport transport, Task<FallbackRpcEndpoints> registration, CancellationToken ct)
    {
        while(true)
        {
            var endpoints = await registration.WaitAsync(ct);
            var attempts = endpoints.All.Select(static endpoint => endpoint.Initialization);
            bool ready = await Task.WhenEach(attempts).AnyAsync(static task => task.IsCompletedSuccessfully, ct);

            lock(_lock)
            {
                ct.ThrowIfCancellationRequested();
                // Disposing a retired list also completes its initialization tasks.
                if(_current?.Transports.GetValueOrDefault(transport) is { } current && current != registration)
                {
                    registration = current;
                    continue;
                }
            }

            if(!ready)
            {
                throw new AggregateException("Every RPC endpoint failed to initialize.",
                    attempts.Select(static task => task.Exception?.InnerException ?? new TaskCanceledException(task))
                );
            }

            return;
        }
    }

    private async Task RunAsync(PeriodicTimer timer, ApiKeyEvmRpcs current)
    {
        while(await timer.WaitForNextTickAsync())
        {
            try
            {
                await current.RefreshAsync();
            }
            catch(OperationCanceledException) when(current.Lifetime.IsCancellationRequested)
            {
                return;
            }
            catch(Exception ex)
            {
                if(logger is not null)
                {
                    RefreshFailed(logger, ex);
                }
            }
        }
    }

    public ValueTask UnregisterAsync(FallbackEvmRpcTransport? transport = null)
    {
        lock(_lock)
        {
            if(_current is null)
            {
                return new ValueTask(_closing);
            }

            if(transport is not null)
            {
                if(!_current.Transports.TryGetValue(transport, out var ready))
                {
                    return ValueTask.CompletedTask;
                }

                if(_current.Transports.Count > 1)
                {
                    _ = _current.Transports.Remove(transport);
                    return new ValueTask(_current.CloseAsync(ready));
                }
            }

            var previous = _current;
            _current = null;
            _timer?.Dispose();
            _timer = null;
            _closing = Task.WhenAll(_closing, previous.StopAsync(_refreshLoop));
            return new ValueTask(_closing);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Failed to refresh the EVM RPC configuration")]
    private static partial void RefreshFailed(ILogger logger, Exception exception);
}
