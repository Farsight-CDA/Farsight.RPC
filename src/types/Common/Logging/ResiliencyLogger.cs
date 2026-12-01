using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Types.Common.Logging;

internal sealed partial class ResiliencyLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    [LoggerMessage(LogLevel.Debug, "Retrying {Method} on {Chain} in {DelaySeconds:0.###}s after attempt {Attempt} failed with {Kind}: {Reason}")]
    public partial void RetryingRequest(string method, string chain, double delaySeconds, int attempt, RpcFailureKind kind, string reason);

    [LoggerMessage(LogLevel.Debug, "Giving up on {Method} on {Chain} with {Kind} after {ElapsedSeconds:0.###}s (attempts: {Attempts}): {Reason}")]
    public partial void GivingUp(string method, string chain, int attempts, double elapsedSeconds, RpcFailureKind kind, string reason);
}
