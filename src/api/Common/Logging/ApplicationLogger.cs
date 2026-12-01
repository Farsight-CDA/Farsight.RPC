using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Api.Common.Logging;

public sealed partial class ApplicationLogger(ILogger logger)
{
    private readonly ILogger _logger = logger;

    [LoggerMessage(LogLevel.Information, "Deprecated chain cleanup deleted {DeletedRpcCount} RPC endpoints and updated {ConfigurationCount} environment entries")]
    public partial void DeprecatedChainsCleanedUp(int deletedRpcCount, int configurationCount);
}
