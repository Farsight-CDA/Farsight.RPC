using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Types;
using Farsight.Rpc.Types;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed partial class GetLogsCheck() : RpcCapabilityCheck(RpcCapability.GetLogs)
{
    private const ulong MAXIMUM_RANGE = 100_000;
    private static readonly ulong[] _fallbackRanges = [10_000, 5_000, 2_000, 1_000, 500, 100];

    public override bool RequiresLatestBlockNumber => true;

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        var eth = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();
        var result = await FindLimitAsync(eth, context.LatestBlockNumber, cancellationToken);

        if(result is not CapabilityProbeResult.EthGetLogsSupported supported)
        {
            return result;
        }

        string? error = await TryGetTaggedRangeErrorAsync(eth, context.FinalizedBlockNumber, supported.Limit, cancellationToken);
        return error is null
            ? result
            : Unsupported($"eth_getLogs up to finalized failed: {error}");
    }

    private static async Task<CapabilityProbeResult> FindLimitAsync(
        IEthRpcModule eth,
        ulong latestBlockNumber,
        CancellationToken cancellationToken
    )
    {
        ulong maximumRange = Math.Min(MAXIMUM_RANGE, latestBlockNumber + 1);

        string error;
        try
        {
            await GetLogsAsync(eth, TargetHeight.Height(latestBlockNumber), latestBlockNumber, maximumRange, cancellationToken);
            return new CapabilityProbeResult.EthGetLogsSupported(maximumRange, Warning: null);
        }
        catch(RpcException ex)
        {
            if(TryParseLimit(ex.Message) is ulong limit)
            {
                return new CapabilityProbeResult.EthGetLogsSupported(Math.Min(limit, MAXIMUM_RANGE), Warning: null);
            }

            error = ex.Message;
        }

        // The error did not state the limit, so search for a range that works.
        foreach(ulong range in _fallbackRanges)
        {
            if(range >= maximumRange)
            {
                continue;
            }

            try
            {
                await GetLogsAsync(eth, TargetHeight.Height(latestBlockNumber), latestBlockNumber, range, cancellationToken);
                return new CapabilityProbeResult.EthGetLogsSupported(range, Warning: error);
            }
            catch(RpcException)
            {
                // Try the next smaller range.
            }
        }

        return Unsupported(error);
    }

    // ReadToTargetAsync in Farsight.Rpc.Sdk reads up to a block tag in requests of up to three quarters of the limit.
    // Some RPCs measure such a range up to the chain head instead, which fails on chains whose finalized block lags far behind it.
    private static async Task<string?> TryGetTaggedRangeErrorAsync(
        IEthRpcModule eth,
        ulong? finalizedBlockNumber,
        ulong limit,
        CancellationToken cancellationToken
    )
    {
        // RPCs without a finalized block are never read up to it
        if(finalizedBlockNumber is not ulong finalizedHeight)
        {
            return null;
        }

        try
        {
            await GetLogsAsync(eth, TargetHeight.Finalized, finalizedHeight, Math.Min(limit - (limit / 4), finalizedHeight + 1), cancellationToken);
            return null;
        }
        catch(RpcException ex)
        {
            return ex.Message;
        }
    }

    private static Task<Log[]> GetLogsAsync(
        IEthRpcModule eth,
        TargetHeight toBlock,
        ulong toBlockNumber,
        ulong range,
        CancellationToken cancellationToken
    )
    {
        ulong fromBlock = toBlockNumber - (range - 1);
        return eth.GetLogsAsync(
            fromBlock == 0 ? TargetHeight.Earliest : TargetHeight.Height(fromBlock),
            toBlock,
            new EventFilter([_probeAddress], EventTopics.Any),
            blockHash: null,
            cancellationToken: cancellationToken
        );
    }

    private static ulong? TryParseLimit(string message)
    {
        var match = LimitErrorRegex().Match(message);
        return match.Success
            && UInt64.TryParse(
                match.Groups["limit"].ValueSpan,
                NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out ulong limit
            )
            && limit > 0
                ? limit
                : null;
    }

    [GeneratedRegex(
        @"(?:limited to [\d,]+\s*-\s*|maximum block range:\s*|maximum \[from,\s*to\] blocks distance:\s*|maximum allowed is\s*|maximum is set to\s*|maximum(?: of)?\s+|limited to (?:a )?|up to (?:a )?|at most\s*|block range limit is\s*|max block range\s*|block range greater than\s*|ranges over\s*|exceeds the limit\s*)(?<limit>[\d,]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex LimitErrorRegex();
}
