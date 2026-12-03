using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Types;
using Farsight.Common;
using Farsight.Rpc.Types;
using System.Buffers;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class CreateAccessListCheck() : RpcCapabilityCheck(RpcCapability.CreateAccessList)
{
    // Errors that show the RPC executed eth_createAccessList, just not successfully for the unfunded probe signer.
    private static readonly SearchValues<string> _executedErrors = SearchValues.Create(
        [
            "insufficient funds",
            "header not found",
        ],
        StringComparison.OrdinalIgnoreCase
    );

    public override bool RequiresLatestBlockNumber => true;

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        var eth = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();

        try
        {
            await eth.CreateAccessListAsync(
                _probeSigner.Address,
                UInt256.Zero,
                ReadOnlyMemory<byte>.Empty,
                new CallOptions
                {
                    From = _probeSigner.Address,
                    GasLimit = 21_000,
                    TargetHeight = TargetHeight.Height(context.LatestBlockNumber),
                },
                cancellationToken: cancellationToken
            );
            return Supported();
        }
        catch(RpcErrorException ex) when(ex.Message.ContainsAny(_executedErrors))
        {
            return Supported();
        }
        catch(RpcException ex)
        {
            return Unsupported(ex.Message);
        }
    }
}
