using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Api.Common.Logging;

public sealed partial class PublicRpcsLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    // Refresh lifecycle
    [LoggerMessage(LogLevel.Information, "Public RPC probing is disabled by configuration")]
    public partial void ProbingDisabled();

    [LoggerMessage(LogLevel.Information, "Refreshing public rpcs...")]
    public partial void Refreshing();

    [LoggerMessage(LogLevel.Information, "Probing {rpcCount} public RPCs from {providerCount} providers")]
    public partial void Probing(int rpcCount, int providerCount);

    [LoggerMessage(LogLevel.Information, "Public RPC refresh completed, stored {validCount} / {totalCount} public endpoints")]
    public partial void RefreshCompleted(int validCount, int totalCount);

    [LoggerMessage(LogLevel.Error, "Exception while refreshing public RPCs")]
    public partial void RefreshFailed(Exception exception);

    // Host resolution
    [LoggerMessage(LogLevel.Debug, "Skipping public RPC host {host}: DNS resolution failed: {type}:{error}")]
    public partial void HostResolutionFailed(string host, string type, string error);

    [LoggerMessage(LogLevel.Information, "Resolved {resolvedCount} / {hostCount} public RPC hosts")]
    public partial void HostsResolved(int resolvedCount, int hostCount);

    // RPC validation
    [LoggerMessage(LogLevel.Debug, "Chain({chainId}): Accepted RPC {rpc} after {durationMs}ms")]
    public partial void RpcAccepted(ulong chainId, Uri rpc, long durationMs);

    [LoggerMessage(LogLevel.Debug, "Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: ChainId mismatch")]
    public partial void RpcChainIdMismatch(ulong chainId, Uri rpc, long durationMs);

    [LoggerMessage(LogLevel.Debug, "Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: {error}")]
    public partial void RpcCapabilityUnsupported(ulong chainId, Uri rpc, long durationMs, string error);

    [LoggerMessage(LogLevel.Debug, "Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: {type}: Truncated HTML Return")]
    public partial void RpcReturnedHtml(ulong chainId, Uri rpc, long durationMs, string type);

    [LoggerMessage(LogLevel.Debug, "Chain({chainId}): Dropping RPC {rpc} after {durationMs}ms: {type}:{error}")]
    public partial void RpcValidationFailed(ulong chainId, Uri rpc, long durationMs, string type, string error);
}
