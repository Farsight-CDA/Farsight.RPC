namespace Farsight.Rpc.Types.Evm;

public readonly record struct RpcFailure(
    RpcFailureKind Kind,
    string Reason
);
