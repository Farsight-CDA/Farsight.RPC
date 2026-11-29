using EtherSharp.Client;
using EtherSharp.RPC.Transport;
using Farsight.Chains;
using Farsight.Common;
using Farsight.Rpc.Api.Common;
using Farsight.Rpc.Api.Configuration;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services.CapabilityChecks;
using Farsight.Rpc.Api.Services.Chainlist;
using Farsight.Rpc.Types;
using Farsight.Rpc.Types.Evm;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Sockets;

namespace Farsight.Rpc.Api.Services;

public partial class PublicRpcRegistry : Singleton
{
    /// <summary>
    /// Cloudflare anycast ranges, shared by many unrelated providers. Source: https://www.cloudflare.com/ips/
    /// </summary>
    private static readonly IPNetwork[] _cloudflareNetworks = [.. new[]
    {
        "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "141.101.64.0/18",
        "108.162.192.0/18", "190.93.240.0/20", "188.114.96.0/20", "197.234.240.0/22", "198.41.128.0/17",
        "162.158.0.0/15", "104.16.0.0/13", "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22",
        "2400:cb00::/32", "2606:4700::/32", "2803:f800::/32", "2405:b500::/32", "2405:8100::/32",
        "2a06:98c0::/29", "2c0f:f248::/32",
    }.Select(IPNetwork.Parse)];

    [Inject]
    private readonly ChainlistApiClient _chainlistSource;
    [Inject]
    private readonly PublicRpcsConfiguration _publicRpcConfiguration;
    [Inject]
    private readonly IMeterFactory _meterFactory;

    /// <summary>
    /// The current registry state. Starts as <see cref="PublicRpcRegistryState.NotReady"/> until the first
    /// refresh completes and stays <see cref="PublicRpcRegistryState.Ready"/> with the last successful
    /// result if later refreshes fail.
    /// </summary>
    public PublicRpcRegistryState State { get; private set; } = PublicRpcRegistryState.NotReady.Instance;

    protected override Task InitializeAsync(CancellationToken cancellationToken)
    {
        _ = _meterFactory.Create(Diagnostics.METER_NAME).CreateObservableGauge<int>(
            "farsight.rpc.public.endpoints",
            ObservePublicRpcCounts,
            description: "Validated public RPC endpoints in the registry, by chain and transport."
        );

        if(!_publicRpcConfiguration.Enabled)
        {
            _logger.LogInformation("Public RPC probing is disabled by configuration");
            State = PublicRpcRegistryState.Disabled.Instance;
        }

        return Task.CompletedTask;
    }

    protected override async Task RunAsync(CancellationToken cancellationToken)
    {
        if(!_publicRpcConfiguration.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(_publicRpcConfiguration.RefreshInterval);

        do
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
        while(await timer.WaitForNextTickAsync(cancellationToken));
    }

    private IEnumerable<Measurement<int>> ObservePublicRpcCounts()
    {
        if(State is not PublicRpcRegistryState.Ready ready)
        {
            yield break;
        }

        foreach(var chain in ChainRegistry.Chains)
        {
            var endpoints = ready.GetRpcs(chain.Name);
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

        await using var scope = _provider.CreateAsyncScope();
        var transientErrorGroups = await scope.ServiceProvider.GetRequiredService<AppDbContext>().RpcErrorGroups
            .AsNoTracking()
            .Where(group => group.Action == RpcErrorAction.Transient)
            .Select(group => new RpcErrorGroupDto(group.Id, group.Name, group.Action, group.Errors))
            .ToArrayAsync(cancellationToken);

        var middleware = new EvmRpcResiliencyMiddleware(
            "public-rpcs",
            transientErrorGroups,
            new EvmRpcResiliencyOptions(
                maxRetryAttempts: 3,
                maxSoftOverwhelmedRetries: 0,
                retryDelay: TimeSpan.FromSeconds(1),
                maxRetryDelay: TimeSpan.FromSeconds(3)
            )
        );

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, _publicRpcConfiguration.ValidationConcurrency),
            CancellationToken = cancellationToken,
        };

        var resolved = await ResolveCandidatesAsync(candidates, parallelOptions);
        var providerGroups = GroupByProvider(resolved).ToArray();

        _logger.LogInformation("Probing {rpcCount} public RPCs from {providerCount} providers", resolved.Length, providerGroups.Length);

        var results = new ConcurrentBag<ChainlistPublicRpc>();

        await Parallel.ForEachAsync(providerGroups, parallelOptions, async (providerGroup, ct) =>
        {
            foreach(var rpc in providerGroup)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(_publicRpcConfiguration.ValidationTimeout);

                if(await ValidateRPCAsync(rpc, middleware, cts.Token))
                {
                    results.Add(rpc.Candidate);
                }
            }
        });

        State = new PublicRpcRegistryState.Ready(
            results
                .GroupBy(x => x.ChainId)
                .ToImmutableDictionary(
                    x => ChainRegistry.Chains.First(y => y.ChainId == x.Key).Name,
                    x => x.Select(y => y.Address).ToImmutableArray()
                ),
            DateTimeOffset.UtcNow
        );

        _logger.LogInformation("Public RPC refresh completed, stored {validCount} / {totalCount} public endpoints",
            results.Count, candidates.Length);
    }

    private async Task<ResolvedPublicRpc[]> ResolveCandidatesAsync(ChainlistPublicRpc[] candidates, ParallelOptions parallelOptions)
    {
        string[] hosts = [.. candidates.Select(candidate => candidate.Address.DnsSafeHost).Distinct()];
        var addressesByHost = new ConcurrentDictionary<string, IPAddress[]>();

        await Parallel.ForEachAsync(hosts, parallelOptions, async (host, ct) =>
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_publicRpcConfiguration.ValidationTimeout);

            try
            {
                addressesByHost[host] = await Dns.GetHostAddressesAsync(host, cts.Token);
            }
            catch(Exception ex) when(ex is SocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                _logger.LogDebug("Skipping public RPC host {host}: DNS resolution failed: {type}:{error}", host, ex.GetType().Name, ex.Message);
            }
        });

        _logger.LogInformation("Resolved {resolvedCount} / {hostCount} public RPC hosts", addressesByHost.Count, hosts.Length);

        return [.. candidates
            .Where(candidate => addressesByHost.ContainsKey(candidate.Address.DnsSafeHost))
            .Select(candidate => new ResolvedPublicRpc(candidate, addressesByHost[candidate.Address.DnsSafeHost]))];
    }

    private static IEnumerable<ResolvedPublicRpc[]> GroupByProvider(ResolvedPublicRpc[] rpcs)
    {
        var domainGroups = rpcs
            .GroupBy(rpc => GetDomain(rpc.Candidate.Address))
            .Select(group => (
                Rpcs: group.ToList(),
                Addresses: group
                    .SelectMany(rpc => rpc.Addresses)
                    .Where(address => !_cloudflareNetworks.Any(network => network.Contains(address)))
                    .ToHashSet()
            ));

        // Each domain group absorbs every provider it shares an address with, so providers never share addresses.
        var providers = new List<(List<ResolvedPublicRpc> Rpcs, HashSet<IPAddress> Addresses)>();
        foreach(var domainGroup in domainGroups)
        {
            foreach(var provider in providers.Where(provider => provider.Addresses.Overlaps(domainGroup.Addresses)).ToArray())
            {
                providers.Remove(provider);
                domainGroup.Rpcs.AddRange(provider.Rpcs);
                domainGroup.Addresses.UnionWith(provider.Addresses);
            }

            providers.Add(domainGroup);
        }

        return providers
            .Select(provider => provider.Rpcs.ToArray())
            .OrderByDescending(provider => provider.Length);
    }

    private static string GetDomain(Uri address)
        => address.HostNameType == UriHostNameType.Dns
            ? String.Join('.', address.IdnHost.Split('.').TakeLast(2))
            : address.DnsSafeHost;

    private async Task<bool> ValidateRPCAsync(ResolvedPublicRpc rpc, EvmRpcResiliencyMiddleware middleware, CancellationToken cancellationToken)
    {
        var ((address, chainId), addresses) = rpc;
        var stopwatch = Stopwatch.StartNew();

        // Connects to the addresses resolved for grouping instead of resolving the host again.
        // TLS and the Host header still use the host. Proxies are skipped since they would bypass the pinned addresses.
        using var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            UseProxy = false,
            ConnectCallback = async (context, ct) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = true
                };

                try
                {
                    await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };

        using var invoker = new HttpMessageInvoker(handler, disposeHandler: false);
        await using var client = EtherClientBuilder.CreateEmpty()
            .WithRPCTransport(provider => address.Scheme is "ws" or "wss"
                ? new WssJsonRpcTransport(address, TimeSpan.FromSeconds(30), provider, [], httpMessageInvoker: invoker)
                : new HttpJsonRpcTransport(address, provider, [], handler))
            .AddRPCMiddleware(middleware)
            .Build();

        try
        {
            await client.InitializeAsync(forceNoQuery: true, cancellationToken: cancellationToken);

            if(client.ChainId != chainId)
            {
                _logger.LogDebug("Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: ChainId mismatch",
                    chainId, address, stopwatch.ElapsedMilliseconds);
                return false;
            }

            var results = await RpcCapabilityProbe.RunChecksAsync(
                client,
                [RpcCapabilityCheck.SendRawTransaction],
                latestBlockNumber: null,
                cancellationToken
            );

            if(results[RpcCapability.SendRawTransaction] is CapabilityProbeResult.Unsupported unsupported)
            {
                _logger.LogDebug(
                    "Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: {error}",
                    chainId,
                    address,
                    stopwatch.ElapsedMilliseconds,
                    unsupported.Error
                );
                return false;
            }

            _logger.LogDebug("Chain({chainId}): Accepted RPC {rpc} after {durationMs}ms",
                chainId, address, stopwatch.ElapsedMilliseconds);
            return true;
        }
        catch(Exception ex)
        {
            if(ex.Message.Contains("<html"))
            {
                _logger.LogDebug("Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: {type}: Truncated HTML Return",
                    chainId, address, stopwatch.ElapsedMilliseconds, ex.GetType().Name);
                return false;
            }

            _logger.LogDebug("Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: {type}:{error}",
                chainId, address, stopwatch.ElapsedMilliseconds, ex.GetType().Name, ex.Message);
            return false;
        }
    }
}
