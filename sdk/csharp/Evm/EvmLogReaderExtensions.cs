using EtherSharp.Client.Modules.Events;
using EtherSharp.Realtime.Events;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Rpc.Sdk.Common.Extensions;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.Logging;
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
            ILogger? logger = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default
        )
        {
            ArgumentOutOfRangeException.ThrowIfZero(maxStepSize);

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
    }

    private static ulong GetBatchToHeight(ulong fromHeight, ulong toHeight, ulong stepSize)
        => fromHeight + Math.Min(stepSize - 1, toHeight - fromHeight);
}
