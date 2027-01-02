using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Sdk.Common.Logging;

internal sealed partial class FallbackTransportLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    [LoggerMessage(LogLevel.Warning, "RPC event handler failed")]
    public partial void EventHandlerFailed(Exception exception);

    [LoggerMessage(
        LogLevel.Debug,
        "Taking {Provider} endpoint {EndpointId} (order {Order}) out of the {Tag} rotation on {Chain} for {CooldownSeconds:0.###}s after {Method} failed with {Kind}: {Reason}"
    )]
    public partial void EndpointUnavailable(
        string provider,
        Guid endpointId,
        int order,
        string tag,
        string chain,
        double cooldownSeconds,
        string method,
        RpcFailureKind kind,
        string reason
    );
}
