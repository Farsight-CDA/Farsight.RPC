using EtherSharp.Common.Exceptions;

namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Thrown when the resiliency middleware or the Farsight RPC transport gives up on an RPC request.
/// </summary>
/// <param name="outcome">How the request failed, used in the exception message.</param>
/// <param name="chain">The chain the request was sent to.</param>
/// <param name="method">The JSON-RPC method of the failed request.</param>
/// <param name="attempts">The number of attempts made, including the first one.</param>
/// <param name="elapsed">The time spent on all attempts and retry delays.</param>
/// <param name="reason">The error message or timeout description of the last attempt.</param>
public closed class RpcRequestFailedException(string outcome, string chain, string method, int attempts, TimeSpan elapsed, string reason)
    : RpcTransportException($"RPC {method} on {chain} {outcome} after {attempts} {(attempts == 1 ? "attempt" : "attempts")} ({elapsed.TotalSeconds:0.###}s): {reason}")
{
    /// <summary>
    /// The JSON-RPC method of the failed request, for example <c>eth_getLogs</c>.
    /// </summary>
    public string Method { get; } = method;

    /// <summary>
    /// The number of attempts made, including the first one.
    /// </summary>
    public int Attempts { get; } = attempts;

    /// <summary>
    /// The error message or timeout description of the last attempt.
    /// </summary>
    public string Reason { get; } = reason;
}
