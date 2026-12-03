using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.Types;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class DebugApiCheck() : RpcCapabilityCheck(RpcCapability.DebugApi)
{
    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await WithTimeoutAsync(
                "Debug API",
                ct => client.Debug.TraceCallCallsAsync(
                    _probeAddress,
                    gasPrice: null,
                    UInt256.Zero,
                    ReadOnlyMemory<byte>.Empty,
                    TargetHeight.Latest,
                    cancellationToken: ct
                ),
                cancellationToken
            );
            return Supported();
        }
        catch(Exception ex) when(ex is RpcException or TimeoutException)
        {
            return Unsupported(ex.Message);
        }
    }
}
