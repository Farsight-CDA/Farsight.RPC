using EtherSharp.RPC.Transport;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Reads and writes the <see cref="EvmRpcRole"/> of a request.
/// </summary>
public static class EvmRpcRequestOptionsExtensions
{
    private static readonly RpcRequestOptionsKey<EvmRpcRole> _roleKey = new RpcRequestOptionsKey<EvmRpcRole>("Farsight.Rpc.Sdk.Evm.Role");

    extension(RpcRequestOptions options)
    {
        /// <summary>
        /// Returns options that route the request to endpoints of the given role.
        /// </summary>
        public RpcRequestOptions WithEvmRole(EvmRpcRole role)
            => options.With(_roleKey, role);

        /// <summary>
        /// Returns the role the request should be routed to, <see cref="EvmRpcRole.Realtime"/> unless set.
        /// </summary>
        public EvmRpcRole GetEvmRole()
            => options.TryGetValue(_roleKey, out var role)
                ? role
                : EvmRpcRole.Realtime;
    }
}
