using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Types;
using Farsight.Rpc.Types;
using System.Buffers.Binary;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class StateOverridesCheck() : RpcCapabilityCheck(RpcCapability.StateOverrides)
{
    // Returns 42.
    private static readonly byte[] _returnConstantCode = Convert.FromHexString("602A60005260206000F3");

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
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
                options: new CallOptions
                {
                    TargetHeight = TargetHeight.Latest,
                    StateOverrides = new Dictionary<Address, AccountOverride>
                    {
                        [_probeAddress] = new AccountOverride(code: _returnConstantCode),
                    },
                },
                cancellationToken: cancellationToken
            );

            return result.Success && IsWord(result.Data.Span, 42)
                ? Supported()
                : Unsupported("eth_call did not execute the overridden code.");
        }
        catch(RpcException ex)
        {
            return Unsupported(ex.Message);
        }
    }

    private static bool IsWord(ReadOnlySpan<byte> data, ulong expected)
        => data.Length == 32
            && !data[..24].ContainsAnyExcept((byte) 0)
            && BinaryPrimitives.ReadUInt64BigEndian(data[24..]) == expected;
}
