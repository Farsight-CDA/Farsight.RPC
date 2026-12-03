using Farsight.Rpc.Sdk.Common.Logging;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Sdk.Common.Extensions;

internal static class LoggerExtensions
{
    extension(ILogger logger)
    {
        public FallbackTransportLogger FallbackTransport => new FallbackTransportLogger(logger);
        public LogReaderLogger LogReader => new LogReaderLogger(logger);
    }
}
