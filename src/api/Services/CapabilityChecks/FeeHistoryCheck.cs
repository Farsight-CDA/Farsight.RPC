using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Types;
using Farsight.Rpc.Types;
using System.Text.Json;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class FeeHistoryCheck() : RpcCapabilityCheck(RpcCapability.FeeHistory)
{
    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var history = await WithTimeoutAsync(
                "eth_feeHistory",
                ct => client.GetFeeHistoryAsync(1, TargetHeight.Latest, [50], cancellationToken: ct),
                cancellationToken
            );

            return history is
            {
                BaseFeePerGas: [_, _],
                GasUsedRatio: [>= 0 and <= 1],
                Reward: [[_]]
            }
                ? Supported()
                : Unsupported("eth_feeHistory did not return two base fees, one gas usage ratio between 0 and 1, and one reward for the requested block.");
        }
        catch(Exception ex) when(ex is RpcException or TimeoutException or JsonException)
        {
            return Unsupported(ex.Message);
        }
    }
}
