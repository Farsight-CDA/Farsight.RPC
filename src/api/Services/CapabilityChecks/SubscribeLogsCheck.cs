using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class SubscribeLogsCheck() : RpcCapabilityCheck(RpcCapability.SubscribeLogs)
{
    public override bool AppliesTo(IEtherClient client)
        => client.AsInternal().Provider.GetRequiredService<IRPCTransport>().SupportsSubscriptions;

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        var eth = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();
        try
        {
            string subscriptionId = await WithTimeoutAsync(
                "eth_subscribe",
                ct => eth.SubscribeLogsAsync(
                    new EventFilter([_probeAddress], EventTopics.Any),
                    cancellationToken: ct
                ),
                cancellationToken
            );

            return String.IsNullOrWhiteSpace(subscriptionId)
                ? Unsupported("eth_subscribe returned an empty subscription id.")
                : Supported();
        }
        catch(Exception ex) when(ex is RpcException or TimeoutException)
        {
            return Unsupported(ex.Message);
        }
    }
}
