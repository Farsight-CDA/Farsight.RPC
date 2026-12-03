namespace Farsight.Rpc.Api.Services.CapabilityChecks;

/// <summary>
/// Chain state read once per probe and shared by all <see cref="RpcCapabilityCheck"/>s.
/// </summary>
/// <param name="LatestBlockNumber">The latest block number, only set for checks that require it.</param>
/// <param name="FinalizedBlockNumber">The finalized block number, <see langword="null"/> if the RPC has none.</param>
public sealed record CapabilityCheckContext(
    ulong LatestBlockNumber,
    ulong? FinalizedBlockNumber
);
