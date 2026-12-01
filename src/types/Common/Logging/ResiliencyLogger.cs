using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Types.Common.Logging;

internal sealed partial class ResiliencyLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    [LoggerMessage(LogLevel.Debug, "Retrying RPC request after {Duration}; Reason={Reason}")]
    public partial void RetryingRequest(TimeSpan duration, string reason);

    [LoggerMessage(LogLevel.Debug, "RPC endpoint is overwhelmed; Reason={Reason}")]
    public partial void EndpointOverwhelmed(string reason);

    [LoggerMessage(LogLevel.Debug, "RPC request timed out; Reason={Reason}")]
    public partial void RequestTimedOut(string reason);
}
