using EtherSharp.RPC.Transport;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Request options that route a request to endpoints of a specific <see cref="EvmRpcRole"/>.
/// </summary>
public static class EvmRpcRequestOptions
{
    /// <summary>
    /// Routes the request to realtime endpoints, the default for requests without a role.
    /// </summary>
    public static RpcRequestOptions Realtime => default;

    /// <summary>
    /// Routes the request to archive endpoints.
    /// </summary>
    public static RpcRequestOptions Archive => default(RpcRequestOptions).WithEvmRole(EvmRpcRole.Archive);
}
