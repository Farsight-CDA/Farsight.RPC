using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Contract;
using EtherSharp.Numerics;
using EtherSharp.Tx;
using EtherSharp.Types;
using Farsight.Rpc.Types;
using System.Text.Json;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

/// <summary>
/// Simulates two blocks where the second reads storage written by the first,
/// so RPCs that do not carry state between simulated blocks also fail this check.
/// </summary>
public sealed class SimulateV1Check() : RpcCapabilityCheck(RpcCapability.SimulateV1)
{
    private const ulong STORED_VALUE = 42;

    // Stores 42 in slot 0.
    private static readonly EvmRuntimeCode _storeConstantCode = new(Convert.FromHexString("602A60005500"));
    // Returns slot 0.
    private static readonly EvmRuntimeCode _returnStorageCode = new(Convert.FromHexString("60005460005260206000F3"));

    private static readonly ITxInput _probeCall = ITxInput.ForEthTransfer(_probeAddress, UInt256.Zero);

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var results = await WithTimeoutAsync(
                "eth_simulateV1",
                ct => client.SimulateV1Async(
                    [
                        (_probeCall, CreateCallOptions(_storeConstantCode)),
                        (_probeCall, CreateCallOptions(_returnStorageCode)),
                    ],
                    TargetHeight.Latest,
                    cancellationToken: ct
                ),
                cancellationToken
            );

            return results is [{ Success: true }, { Success: true } read] && IsWord(read.Data.Span, STORED_VALUE)
                ? Supported()
                : Unsupported("eth_simulateV1 did not carry state from the first simulated block into the second.");
        }
        catch(Exception ex) when(ex is RpcException or TimeoutException or JsonException)
        {
            return Unsupported(ex.Message);
        }
    }

    private static SimulateCallOptions CreateCallOptions(EvmRuntimeCode code)
        => new SimulateCallOptions
        {
            StateOverrides = new Dictionary<Address, AccountOverride>
            {
                [_probeAddress] = new AccountOverride(code: code),
            },
        };
}
