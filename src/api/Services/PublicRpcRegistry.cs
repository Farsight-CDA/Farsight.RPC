using EtherSharp.Client;
using EtherSharp.RPC.Transport;
using Farsight.Chains;
using Farsight.Common;
using Farsight.Rpc.Api.Common;
using Farsight.Rpc.Api.Configuration;
using Farsight.Rpc.Api.Services.CapabilityChecks;
using Farsight.Rpc.Api.Services.Chainlist;
using Farsight.Rpc.Types;
using System.Collections.Immutable;
using System.Diagnostics.Metrics;

namespace Farsight.Rpc.Api.Services;

public partial class PublicRpcRegistry : Singleton
{
    [Inject]
    private readonly ChainlistApiClient _chainlistSource;
    [Inject]
    private readonly PublicRpcsConfiguration _publicRpcConfiguration;
    [Inject]
    private readonly IMeterFactory _meterFactory;

    private ImmutableDictionary<string, ImmutableArray<Uri>> _publicRpcs = [];
    public DateTimeOffset? LastUpdatedAt { get; private set; }

    public ImmutableArray<Uri> GetWorkingRpcs(string chain)
        => _publicRpcs.TryGetValue(chain, out var endpoints) ? endpoints : [];

    protected override Task InitializeAsync(CancellationToken cancellationToken)
    {
        _ = _meterFactory.Create(Diagnostics.METER_NAME).CreateObservableGauge<int>(
            "farsight.rpc.public.endpoints",
            ObservePublicRpcCounts,
            description: "Validated public RPC endpoints in the registry, by chain and transport."
        );

#if DEBUG
        _logger.LogInformation("Public RPC probing is disabled in Debug builds");
        return Task.CompletedTask;
#else
        return RefreshPublicRPCsAsync(cancellationToken);
#endif
    }

#if DEBUG
    protected override Task RunAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
#else
    protected override async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_publicRpcConfiguration.RefreshInterval);

        while(await timer.WaitForNextTickAsync(cancellationToken))
        {
            try
            {
                await RefreshPublicRPCsAsync(cancellationToken);
            }
            catch(Exception ex) when(!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Exception while refreshing public RPCs");
            }
        }
    }
#endif

    private IEnumerable<Measurement<int>> ObservePublicRpcCounts()
    {
        var publicRpcs = _publicRpcs;
        foreach(var chain in ChainRegistry.Chains)
        {
            var endpoints = publicRpcs.TryGetValue(chain.Name, out var registeredEndpoints) ? registeredEndpoints : [];
            int webSocketCount = endpoints.Count(static address => address.Scheme is "ws" or "wss");
            var chainTag = new KeyValuePair<string, object?>("chain", chain.Name);

            yield return new Measurement<int>(
                endpoints.Length - webSocketCount,
                chainTag,
                new KeyValuePair<string, object?>("transport", "http")
            );
            yield return new Measurement<int>(
                webSocketCount,
                chainTag,
                new KeyValuePair<string, object?>("transport", "wss")
            );
        }
    }

    private async Task RefreshPublicRPCsAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Refreshing public rpcs...");

        var candidates = await _chainlistSource.FetchPublicRPCsAsync(cancellationToken);

        var results = new List<ChainlistPublicRpc>();
        var resultsLock = new Lock();

        await Parallel.ForAsync(0, candidates.Length, new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, _publicRpcConfiguration.ValidationConcurrency),
            CancellationToken = cancellationToken,
        }, async (i, ct) =>
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_publicRpcConfiguration.ValidationTimeout);

            var candidate = candidates[i];

            bool isValid = await ValidateRPCAsync(candidate.ChainId, candidate.Address, cts.Token);

            if(!isValid)
            {
                return;
            }

            lock(resultsLock)
            {
                results.Add(candidate);
            }
        });

        _publicRpcs = results
            .GroupBy(x => x.ChainId)
            .ToImmutableDictionary(
                x => ChainRegistry.Chains.First(y => y.ChainId == x.Key).Name,
                x => x.Select(y => y.Address).ToImmutableArray()
            );
        LastUpdatedAt = DateTimeOffset.UtcNow;

        _logger.LogInformation("Public RPC refresh completed, stored {validCount} / {totalCount} public endpoints",
            results.Count, candidates.Length);
    }

    private async Task<bool> ValidateRPCAsync(ulong chainId, Uri address, CancellationToken cancellationToken)
    {
        //ToDo: Install resiliency middleware
        await using var client = EtherClientBuilder.CreateEmpty()
            .WithRPCTransport(provider => address.Scheme is "ws" or "wss"
                ? new WssJsonRpcTransport(address, TimeSpan.FromSeconds(30), provider, [])
                : new HttpJsonRpcTransport(address, provider, []))
            .Build();

        try
        {
            await client.InitializeAsync(forceNoQuery: true, cancellationToken: cancellationToken);

            if(client.ChainId != chainId)
            {
                _logger.LogDebug("Chain({chainId}): Dropping RPC {rpc}: ChainId mismatch", chainId, address);
                return false;
            }

            var results = await RpcCapabilityProbe.RunChecksAsync(
                client,
                [RpcCapabilityCheck.SendRawTransaction],
                cancellationToken
            );

            if(results[RpcCapability.SendRawTransaction] is CapabilityProbeResult.Unsupported unsupported)
            {
                _logger.LogDebug(
                    "Chain({chainId}): Dropping RPC {rpc}: {error}",
                    chainId,
                    address,
                    unsupported.Error
                );
                return false;
            }

            return true;
        }
        catch(Exception ex)
        {
            if(ex.Message.Contains("<html"))
            {
                _logger.LogDebug("Chain({chainId}): Dropping RPC {rpc}: {type}: Truncated HTML Return", chainId, address, ex.GetType().Name);
                return false;
            }

            _logger.LogDebug("Chain({chainId}): Dropping RPC {rpc}: {type}:{error}", chainId, address, ex.GetType().Name, ex.Message);
            return false;
        }
    }
}
