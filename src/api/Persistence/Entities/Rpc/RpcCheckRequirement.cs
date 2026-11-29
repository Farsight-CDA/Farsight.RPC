namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public sealed class RpcCheckRequirement
{
    public required Guid CheckId { get; init; }
    public required Guid TagId { get; init; }
    public required int MinCount { get; set; }

    //Navigation Property
    public RpcCheck? Check { get; private set; }

    //Navigation Property
    public RpcTag? Tag { get; private set; }
}
