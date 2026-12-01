namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Thrown when an RPC request still fails with a transient error after all retry attempts are used up.
/// </summary>
/// <param name="chain">The chain the request was sent to.</param>
/// <param name="method">The JSON-RPC method of the failed request.</param>
/// <param name="attempts">The number of attempts made, including the first one.</param>
/// <param name="elapsed">The time spent on all attempts and retry delays.</param>
/// <param name="reason">The error message of the last attempt.</param>
public sealed class RpcRetriesExhaustedException(string chain, string method, int attempts, TimeSpan elapsed, string reason)
    : RpcRequestFailedException("failed", chain, method, attempts, elapsed, reason);
