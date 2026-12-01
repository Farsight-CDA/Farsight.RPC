using Farsight.Rpc.Api.Common.Logging;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Api.Common.Extensions;

public static class LoggerExtensions
{
    extension(ILogger logger)
    {
        public ApplicationLogger Application => new ApplicationLogger(logger);
        public AuthLogger Auth => new AuthLogger(logger);
        public PublicRpcsLogger PublicRpcs => new PublicRpcsLogger(logger);
    }
}
