using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Types;
using Farsight.Common;
using Farsight.Rpc.Types;
using System.Buffers;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class TracingApiCheck() : RpcCapabilityCheck(RpcCapability.TracingApi)
{
    // Tracing a non-existent transaction fails with one of these when the trace namespace is available.
    private static readonly SearchValues<string> _missingTransactionErrors = SearchValues.Create(
        [
            "transaction not found",
            "receipt could not be found",
        ],
        StringComparison.OrdinalIgnoreCase
    );

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await WithTimeoutAsync(
                "Tracing API",
                ct => client.Trace.TraceTransactionCallsAsync(Bytes32.Zero, cancellationToken: ct),
                cancellationToken
            );
            return Supported();
        }
        catch(RpcErrorException ex) when(ex.Message.ContainsAny(_missingTransactionErrors))
        {
            return Supported();
        }
        catch(Exception ex) when(ex is RpcException or TimeoutException)
        {
            return Unsupported(ex.Message);
        }
    }
}
