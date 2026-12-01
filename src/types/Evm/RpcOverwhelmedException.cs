namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Thrown when an RPC endpoint cannot handle a request, either by rejecting it as overloaded or by not responding in time.
/// Callers can react by sending smaller requests, for example fewer calls per batch or a narrower block range.
/// </summary>
/// <inheritdoc cref="RpcRequestFailedException" path="/param"/>
public closed class RpcOverwhelmedException(string outcome, string chain, string method, int attempts, TimeSpan elapsed, string reason)
    : RpcRequestFailedException(outcome, chain, method, attempts, elapsed, reason)
{
    /// <summary>
    /// Thrown when the endpoint rejects the request with an error from an overwhelmed error group.
    /// Hard overwhelmed errors are thrown immediately; soft overwhelmed errors once their retries are used up.
    /// </summary>
    /// <param name="chain">The chain the request was sent to.</param>
    /// <param name="method">The JSON-RPC method of the failed request.</param>
    /// <param name="attempts">The number of attempts made, including the first one.</param>
    /// <param name="elapsed">The time spent on all attempts and retry delays.</param>
    /// <param name="reason">The error message returned by the endpoint.</param>
    public sealed class Rejected(string chain, string method, int attempts, TimeSpan elapsed, string reason)
        : RpcOverwhelmedException("was rejected as overwhelmed", chain, method, attempts, elapsed, reason);

    /// <summary>
    /// Thrown when the endpoint does not respond in time and the timeout retries are used up.
    /// </summary>
    /// <param name="chain">The chain the request was sent to.</param>
    /// <param name="method">The JSON-RPC method of the failed request.</param>
    /// <param name="attempts">The number of attempts made, including the first one.</param>
    /// <param name="elapsed">The time spent on all attempts and retry delays.</param>
    /// <param name="reason">A description of the timeout.</param>
    public sealed class Timeout(string chain, string method, int attempts, TimeSpan elapsed, string reason)
        : RpcOverwhelmedException("timed out", chain, method, attempts, elapsed, reason);
}
