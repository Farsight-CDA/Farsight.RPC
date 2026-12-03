using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Sdk.Common.Logging;

internal sealed partial class LogReaderLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    [LoggerMessage(
        LogLevel.Debug,
        "eth_getLogs overwhelmed the RPC for blocks {FromHeight}-{ToHeight}, retrying with {StepSize} blocks"
    )]
    public partial void ReducedStepSize(Exception exception, ulong fromHeight, ulong toHeight, ulong stepSize);
}
