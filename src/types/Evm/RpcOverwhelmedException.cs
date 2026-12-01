namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Thrown when an RPC endpoint cannot handle a request, either by rejecting it as overloaded or by not responding in time.
/// Callers can react by sending smaller requests, for example fewer calls per batch or a narrower block range.
/// </summary>
/// <param name="reason">The error message or timeout description that caused the failure.</param>
/// <param name="message">The exception message.</param>
public closed class RpcOverwhelmedException(string reason, string message)
    : Exception(message)
{
    /// <summary>
    /// The error message or timeout description that caused the failure.
    /// </summary>
    public string Reason { get; } = reason;

    /// <summary>
    /// Thrown when the endpoint rejects the request with an error from an overwhelmed error group.
    /// Hard overwhelmed errors are thrown immediately; soft overwhelmed errors once their retries are used up.
    /// </summary>
    /// <param name="reason">The error message returned by the endpoint.</param>
    public sealed class Rejected(string reason)
        : RpcOverwhelmedException(reason, $"RPC endpoint is overwhelmed: {reason}");

    /// <summary>
    /// Thrown when the endpoint does not respond in time and the timeout retries are used up.
    /// </summary>
    /// <param name="reason">A description of the timeout.</param>
    public sealed class Timeout(string reason)
        : RpcOverwhelmedException(reason, $"RPC request timed out: {reason}");
}
