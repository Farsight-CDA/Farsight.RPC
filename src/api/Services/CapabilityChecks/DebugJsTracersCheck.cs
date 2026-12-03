using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.Types;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class DebugJsTracersCheck() : RpcCapabilityCheck(RpcCapability.DebugJsTracers)
{
    private const string JS_TRACER = "{step:function(){},fault:function(){},result:function(){return 1;}}";

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        try
        {
            int result = await WithTimeoutAsync(
                "Debug JS tracer",
                ct => client.Debug.TraceCallJavaScriptAsync<object, int>(
                    _probeAddress,
                    gasPrice: null,
                    UInt256.Zero,
                    ReadOnlyMemory<byte>.Empty,
                    TargetHeight.Latest,
                    new JavaScriptTracer(JS_TRACER),
                    new { },
                    cancellationToken: ct
                ),
                cancellationToken
            );

            return result == 1
                ? Supported()
                : Unsupported("Debug API did not return the expected JavaScript tracer result.");
        }
        catch(Exception ex) when(ex is RpcException or TimeoutException)
        {
            return Unsupported(ex.Message);
        }
    }
}
