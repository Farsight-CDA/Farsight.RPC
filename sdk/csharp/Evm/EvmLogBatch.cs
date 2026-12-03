using System.Collections.Immutable;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Logs read for a block range.
/// </summary>
/// <param name="FromHeight">The first block of the range.</param>
/// <param name="ToHeight">The last block of the range; all logs up to and including it are part of the batch.</param>
/// <param name="Logs">The logs in the range, ordered by block and log index.</param>
/// <param name="FetchDuration">How long reading the range took, including retries with smaller ranges.</param>
public sealed record EvmLogBatch<TLog>(
    ulong FromHeight,
    ulong ToHeight,
    ImmutableArray<TLog> Logs,
    TimeSpan FetchDuration
);
