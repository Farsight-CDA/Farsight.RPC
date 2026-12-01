namespace Farsight.Rpc.Types.Evm;

public readonly record struct RpcFailure(
    RpcErrorAction Action,
    string Reason
);
