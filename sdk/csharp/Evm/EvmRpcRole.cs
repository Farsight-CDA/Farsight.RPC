namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// The kind of RPC endpoint a request should be sent to.
/// </summary>
public enum EvmRpcRole
{
    /// <summary>
    /// Endpoints for requests at or near the chain head.
    /// </summary>
    Realtime,

    /// <summary>
    /// Endpoints with historical state and log access.
    /// </summary>
    Archive
}
