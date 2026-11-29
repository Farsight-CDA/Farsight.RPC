namespace Farsight.Rpc.Api.Services.CapabilityChecks;

/// <summary>
/// The outcome of a single <see cref="RpcCapabilityCheck"/>.
/// </summary>
public union CapabilityProbeResult(
    CapabilityProbeResult.Supported,
    CapabilityProbeResult.EthGetLogsSupported,
    CapabilityProbeResult.Unsupported
)
{
    public sealed record Supported;

    /// <summary>
    /// eth_getLogs works for ranges up to <paramref name="Limit"/> blocks.
    /// <paramref name="Warning"/> holds the original error if the limit had to be searched for.
    /// </summary>
    public sealed record EthGetLogsSupported(ulong Limit, string? Warning);

    public sealed record Unsupported(string Error);
}
