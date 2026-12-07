using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Types;
using Farsight.Rpc.Types;
using System.Buffers.Binary;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

/// <summary>
/// Observes the overridden block timestamp through code injected with a state override,
/// so RPCs without state override support also fail this check.
/// </summary>
public sealed class BlockOverridesCheck() : RpcCapabilityCheck(RpcCapability.BlockOverrides)
{
    private const uint BLOCK_OVERRIDE_TIMESTAMP = 4_102_444_800;

    // Returns TIMESTAMP.
    private static readonly byte[] _returnTimestampCode = Convert.FromHexString("4260005260206000F3");
    // Stops only if TIMESTAMP matches the override; otherwise reverts.
    private static readonly byte[] _requireTimestampCode =
        Convert.FromHexString($"4263{BLOCK_OVERRIDE_TIMESTAMP:X8}14600F5760006000FD5B00");

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await WithTimeoutAsync(
                "Block overrides",
                ct => CheckBlockOverridesAsync(client, ct),
                cancellationToken
            );
        }
        catch(TimeoutException ex) when(!cancellationToken.IsCancellationRequested)
        {
            return Unsupported(ex.Message);
        }
    }

    private static async Task<CapabilityProbeResult> CheckBlockOverridesAsync(
        IEtherClient client,
        CancellationToken cancellationToken
    )
    {
        var eth = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();
        try
        {
            var result = await eth.CallAsync(
                to: _probeAddress,
                gasPrice: null,
                value: UInt256.Zero,
                data: ReadOnlyMemory<byte>.Empty,
                options: CreateCallOptions(_returnTimestampCode),
                cancellationToken: cancellationToken
            );

            if(!result.Success || !IsWord(result.Data.Span, BLOCK_OVERRIDE_TIMESTAMP))
            {
                return Unsupported("eth_call did not apply the block override.");
            }
        }
        catch(RpcException ex)
        {
            return Unsupported(ex.Message);
        }

        // Some RPCs apply block overrides in eth_call but ignore them in eth_estimateGas.
        try
        {
            ulong gas = await eth.EstimateGasAsync(
                to: _probeAddress,
                value: UInt256.Zero,
                data: ReadOnlyMemory<byte>.Empty,
                options: CreateCallOptions(_requireTimestampCode),
                cancellationToken: cancellationToken
            );

            return gas > 21_000
                ? Supported()
                : Unsupported("eth_estimateGas did not execute the block override probe code.");
        }
        catch(RpcException ex)
        {
            return Unsupported($"eth_estimateGas block override probe failed: {ex.Message}");
        }
    }

    private static bool IsWord(ReadOnlySpan<byte> data, ulong expected)
        => data.Length == 32
            && !data[..24].ContainsAnyExcept((byte) 0)
            && BinaryPrimitives.ReadUInt64BigEndian(data[24..]) == expected;

    private static CallOptions CreateCallOptions(byte[] code)
        => new CallOptions
        {
            TargetHeight = TargetHeight.Latest,
            StateOverrides = new Dictionary<Address, AccountOverride>
            {
                [_probeAddress] = new AccountOverride(code: code),
            },
            BlockOverrides = new BlockOverride(Time: BLOCK_OVERRIDE_TIMESTAMP),
        };
}
