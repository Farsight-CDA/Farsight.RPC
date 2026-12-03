using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Types;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class ArchiveCheck() : RpcCapabilityCheck(RpcCapability.Archive)
{
    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        var eth = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();
        try
        {
            await eth.GetBalanceAsync(_probeAddress, TargetHeight.Height(1), cancellationToken: cancellationToken);
            await eth.GetTransactionCountAsync(_probeAddress, TargetHeight.Height(1), cancellationToken: cancellationToken);
            return Supported();
        }
        catch(RpcException ex)
        {
            return Unsupported(ex.Message);
        }
    }
}
