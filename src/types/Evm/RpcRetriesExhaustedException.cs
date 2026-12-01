namespace Farsight.Rpc.Types.Evm;

/// <summary>
/// Thrown when an RPC request still fails with a transient error after all retry attempts are used up.
/// </summary>
/// <param name="reason">The error message of the last failed attempt.</param>
public sealed class RpcRetriesExhaustedException(string reason)
    : Exception($"RPC retries exhausted: {reason}")
{
    /// <summary>
    /// The error message of the last failed attempt.
    /// </summary>
    public string Reason { get; } = reason;
}
