using EtherSharp.Client.Modules.Blocks;
using EtherSharp.Client.Modules.Events;
using EtherSharp.Realtime.Events;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Rpc.Sdk.Common.Extensions;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Reads logs in block ranges that stay within the limits of the RPC.
/// </summary>
public static class EvmLogReaderExtensions
{
    extension<TLog>(IConfiguredEventsModule<TLog> logs)
        where TLog : ITxLog<TLog>
    {
        /// <summary>
        /// Reads the logs from <paramref name="fromHeight"/> to <paramref name="toHeight"/> in batches of at most <paramref name="maxStepSize"/> blocks.
        /// Batches that overwhelm the RPC are retried with fewer blocks.
        /// </summary>
        /// <remarks>
        /// Every batch is returned, including empty ones.
        /// </remarks>
        public async IAsyncEnumerable<EvmLogBatch<TLog>> ReadRangeAsync(
            ulong fromHeight,
            ulong toHeight,
            ulong maxStepSize,
            RpcRequestOptions requestOptions = default,
            [EnumeratorCancellation] CancellationToken cancellationToken = default
        )
        {
            ArgumentOutOfRangeException.ThrowIfZero(maxStepSize);
            var logger = GetProvider(logs).GetService<ILoggerFactory>()?.CreateLogger(typeof(EvmLogReaderExtensions));

            while(fromHeight <= toHeight)
            {
                long startTime = Stopwatch.GetTimestamp();
                ulong batchToHeight = GetBatchToHeight(fromHeight, toHeight, maxStepSize);
                TLog[] batchLogs;

                for(ulong divisor = 4; ; divisor *= 2)
                {
                    try
                    {
                        batchLogs = await logs.GetAllAsync(
                            TargetHeight.Height(fromHeight),
                            TargetHeight.Height(batchToHeight),
                            requestOptions: requestOptions,
                            cancellationToken: cancellationToken
                        );
                        break;
                    }
                    catch(RpcOverwhelmedException ex) when(maxStepSize / divisor > 1)
                    {
                        logger?.LogReader.ReducedStepSize(ex, fromHeight, batchToHeight, maxStepSize / divisor);
                        batchToHeight = GetBatchToHeight(fromHeight, toHeight, maxStepSize / divisor);
                    }
                }

                yield return new EvmLogBatch<TLog>(fromHeight, batchToHeight, [.. batchLogs], Stopwatch.GetElapsedTime(startTime));
                fromHeight = batchToHeight + 1;
            }
        }

        /// <summary>
        /// Reads the logs from <paramref name="fromHeight"/> up to the block <paramref name="target"/> resolves to.
        /// </summary>
        /// <remarks>
        /// If the range fits into one request, it is read in a single request up to <paramref name="target"/>, which the backend serving it resolves itself,
        /// so a backend that is behind returns fewer blocks instead of incomplete ones.
        /// If that request overwhelms the RPC, the range is read again with a smaller step size.
        /// </remarks>
        /// <param name="upperBound">A block number at or above the one <paramref name="target"/> resolves to, e.g. the <c>latest</c> block number from any RPC.</param>
        /// <param name="target">The block tag to read up to, e.g. <c>finalized</c>.</param>
        public async IAsyncEnumerable<EvmLogBatch<TLog>> ReadToTargetAsync(
            ulong fromHeight,
            ulong upperBound,
            TargetHeight target,
            ulong maxStepSize,
            RpcRequestOptions requestOptions = default,
            [EnumeratorCancellation] CancellationToken cancellationToken = default
        )
        {
            ArgumentOutOfRangeException.ThrowIfZero(maxStepSize);

            // Leaves room for backends that are a few blocks ahead of the height the range was checked against
            ulong headroom = maxStepSize / 5;
            // Starts at the last block that was already read, as RPCs reject ranges that start above the block target resolves to
            ulong requestFromHeight = fromHeight == 0 ? 0 : fromHeight - 1;

            if(upperBound + headroom >= requestFromHeight + maxStepSize)
            {
                var targetBlock = await GetProvider(logs).GetRequiredService<IBlocksModule>().GetBlockAtHeightAsync(target, requestOptions, cancellationToken)
                    ?? throw new InvalidOperationException($"RPC returned no block for {target}");
                ulong targetHeight = targetBlock.Number
                    ?? throw new InvalidOperationException($"RPC returned no block number for {target}");

                if(targetHeight + headroom >= requestFromHeight + maxStepSize)
                {
                    await foreach(var batch in logs.ReadRangeAsync(fromHeight, targetHeight - headroom, maxStepSize, requestOptions, cancellationToken))
                    {
                        yield return batch;
                    }

                    yield break;
                }
            }

            long startTime = Stopwatch.GetTimestamp();
            ulong reducedStepSize = Math.Min(maxStepSize, upperBound - requestFromHeight + 1) / 4;
            TLog[]? targetLogs = null;

            try
            {
                targetLogs = await logs.GetAllAsync(
                    TargetHeight.Height(requestFromHeight),
                    target,
                    requestOptions: requestOptions,
                    cancellationToken: cancellationToken
                );
            }
            catch(RpcOverwhelmedException) when(reducedStepSize > 1)
            {
            }

            if(targetLogs is null)
            {
                await foreach(var batch in logs.ReadToTargetAsync(fromHeight, upperBound, target, reducedStepSize, requestOptions, cancellationToken))
                {
                    yield return batch;
                }

                yield break;
            }

            var newLogs = targetLogs
                .Where(log => log.Event.BlockNumber >= fromHeight)
                .ToImmutableArray();

            if(newLogs.Length == 0)
            {
                yield break;
            }

            yield return new EvmLogBatch<TLog>(fromHeight, newLogs[^1].Event.BlockNumber, newLogs, Stopwatch.GetElapsedTime(startTime));
        }
    }

    private static IServiceProvider GetProvider<TLog>(IConfiguredEventsModule<TLog> logs)
        where TLog : ITxLog<TLog>
        => logs is IInternalEventsModule internalLogs
            ? internalLogs.Provider
            : throw new ArgumentException("Logs can only be read from events modules created by an EtherClient.", nameof(logs));

    private static ulong GetBatchToHeight(ulong fromHeight, ulong toHeight, ulong stepSize)
        => fromHeight + Math.Min(stepSize - 1, toHeight - fromHeight);
}
