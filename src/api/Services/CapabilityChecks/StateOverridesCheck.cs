using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Contract;
using EtherSharp.Numerics;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Types;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class StateOverridesCheck() : RpcCapabilityCheck(RpcCapability.StateOverrides)
{
    // Returns 42.
    private static readonly EvmRuntimeCode _returnConstantCode = new(Convert.FromHexString("602A60005260206000F3"));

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
}
