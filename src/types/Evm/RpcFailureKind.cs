namespace Farsight.Rpc.Types.Evm;

public enum RpcFailureKind
{
    Transient,
    SoftOverwhelmed,
    HardOverwhelmed,
    Timeout
}
