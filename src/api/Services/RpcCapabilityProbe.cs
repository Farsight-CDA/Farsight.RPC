using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Query;
using EtherSharp.Types;
using Farsight.Common;
using Farsight.Rpc.Api.Services.CapabilityChecks;
using Farsight.Rpc.Types;
using Farsight.Rpc.Types.Evm;

namespace Farsight.Rpc.Api.Services;

public sealed partial class RpcCapabilityProbe : Transient
{
    public async Task<RpcProbeResult> ProbeAsync(
        Uri address,
        RpcErrorGroupDto[] errorGroups,
        CancellationToken cancellationToken = default
    )
    {
        var clientBuilder = address.Scheme is "ws" or "wss"
            ? EtherClientBuilder.CreateForWebsocket(address)
            : EtherClientBuilder.CreateForHttpRpc(address);
        clientBuilder.AddRPCMiddleware(new EvmRpcResiliencyMiddleware(
            address.Host,
            errorGroups.Where(group => group.Action == RpcErrorAction.Transient))
        );

        await using var client = clientBuilder.Build();

        var (latestBlockNumber, latestBlockTime, compatibility) = await client.InitializeAsync(
            IQuery.Combine(
                IQuery.GetBlockHeight(),
                IQuery.GetBlockTimestamp(),
                IQuery.GetCompatibilityReport()),
            cancellationToken: cancellationToken
        );

        var context = new CapabilityCheckContext(latestBlockNumber, await TryGetFinalizedBlockNumberAsync(client, cancellationToken));
        var results = await RunChecksAsync(client, RpcCapabilityCheck.All, context, cancellationToken);

        var capabilities = new List<RpcCapability>(results.Count);
        var errors = new List<RpcCapabilityError>();
        ulong? ethGetLogsLimit = null;

        foreach(var (capability, result) in results)
        {
            switch(result)
            {
                case CapabilityProbeResult.Supported:
                    capabilities.Add(capability);
                    break;
                case CapabilityProbeResult.EthGetLogsSupported getLogs:
                    capabilities.Add(capability);
                    ethGetLogsLimit = getLogs.Limit;
                    if(getLogs.Warning is not null)
                    {
                        errors.Add(new RpcCapabilityError(capability, getLogs.Warning));
                    }
                    break;
                case CapabilityProbeResult.Unsupported unsupported:
                    errors.Add(new RpcCapabilityError(capability, unsupported.Error));
                    break;
            }
        }

        return new RpcProbeResult(
            client.ChainId,
            latestBlockNumber,
            latestBlockTime,
            new RpcCompatibilityReport(
                compatibility.SupportsPush0,
                compatibility.SupportsMCopy,
                compatibility.SupportsTStore,
                compatibility.SupportsBaseFee),
            [.. capabilities],
            ethGetLogsLimit,
            errors.Count == 0 ? null : [.. errors]
        );
    }

    public static async Task<IReadOnlyDictionary<RpcCapability, CapabilityProbeResult>> RunChecksAsync(
        IEtherClient client,
        IEnumerable<RpcCapabilityCheck> checks,
        CapabilityCheckContext? context,
        CancellationToken cancellationToken
    )
    {
        var applicableChecks = checks.Where(check => check.AppliesTo(client)).ToArray();

        if(context is null && applicableChecks.Any(check => check.RequiresLatestBlockNumber))
        {
            throw new ArgumentNullException(nameof(context), "A requested check requires the latest block number.");
        }

        var results = new Dictionary<RpcCapability, CapabilityProbeResult>();
        foreach(var check in applicableChecks)
        {
            // Only checks that do not require the block number can observe the fallback.
            results[check.Capability] = await check.RunAsync(client, context ?? new CapabilityCheckContext(0, null), cancellationToken);
        }
        return results;
    }

    // Some chains and RPCs have no finalized block
    private static async Task<ulong?> TryGetFinalizedBlockNumberAsync(IEtherClient client, CancellationToken cancellationToken)
    {
        try
        {
            var block = await client.Blocks.GetBlockAtHeightAsync(TargetHeight.Finalized, cancellationToken: cancellationToken);
            return block?.Number;
        }
        catch(RpcException)
        {
            return null;
        }
    }
}
