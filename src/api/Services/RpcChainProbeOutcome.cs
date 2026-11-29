using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Services;

public union RpcChainProbeOutcome(RpcProbeResult, RpcChainProbeOutcome.Failure)
{
    public sealed record Failure(string Message, int StatusCode);
}
