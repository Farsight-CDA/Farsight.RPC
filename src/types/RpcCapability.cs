namespace Farsight.Rpc.Types;

// Values are persisted as integers, so they must stay stable. 5 was the former shared Subscriptions capability.
public enum RpcCapability
{
    Archive = 0,
    DebugApi = 1,
    TracingApi = 2,
    StateOverrides = 3,
    BlockOverrides = 4,
    GetLogs = 6,
    SendRawTransaction = 7,
    DebugJsTracers = 8,
    CreateAccessList = 9,
    SubscribeNewHeads = 10,
    SubscribeLogs = 11,
    FeeHistory = 12,
    SimulateV1 = 13,
}
