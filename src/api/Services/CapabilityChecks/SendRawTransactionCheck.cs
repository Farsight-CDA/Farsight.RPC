using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Tx;
using EtherSharp.Tx.Legacy;
using Farsight.Common;
using Farsight.Rpc.Types;
using System.Buffers;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

public sealed class SendRawTransactionCheck() : RpcCapabilityCheck(RpcCapability.SendRawTransaction)
{
    // The probe signer is unfunded, so a working RPC rejects the transaction with one of these.
    private static readonly SearchValues<string> _rejectedTransactionErrors = SearchValues.Create(
        [
            "insufficient funds",
            "Insufficient balance",
            "insufficient fee",
            "tx fee",
            "exceeds transaction sender account balance",
            "gas price",
            "base fee",
            "already known",
            "transaction underpriced",
            "insufficient to cover the transaction cost",
            "Gas limit too low",
            "the sender account doesn't exist",
            "cannot pay gas",
            "Transaction fee too low",
            "value transfer not allowed",
        ],
        StringComparison.OrdinalIgnoreCase
    );

    public override async Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    )
    {
        var eth = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();
        var transaction = new LegacyTransaction(
            ChainId: client.ChainId,
            Gas: 21_000,
            // A future nonce can be queued before the node checks the sender's balance.
            Nonce: 0,
            Input: ITxInput.ForEthTransfer(_probeSigner.Address, 1),
            GasPrice: UInt256.Pow(10, 9)
        );
        var signedTx = await _probeSigner.SignTransactionAsync(transaction, cancellationToken);

        try
        {
            await eth.SendRawTransactionAsync(signedTx.EncodedTx, cancellationToken: cancellationToken);
            return Unsupported("RPC unexpectedly accepted the eth_sendRawTransaction probe transaction.");
        }
        catch(RpcErrorException ex) when(ex.Message.ContainsAny(_rejectedTransactionErrors))
        {
            return Supported();
        }
        catch(RpcException ex)
        {
            return Unsupported(ex.Message);
        }
    }
}
