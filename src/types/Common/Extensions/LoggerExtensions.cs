using Farsight.Rpc.Types.Common.Logging;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Types.Common.Extensions;

internal static class LoggerExtensions
{
    extension(ILogger logger)
    {
        public ResiliencyLogger Resiliency => new ResiliencyLogger(logger);
    }
}
