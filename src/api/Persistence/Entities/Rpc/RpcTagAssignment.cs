namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public sealed class RpcTagAssignment
{
    public required Guid TagId { get; init; }
    public required Guid RpcId { get; init; }

    //Navigation Property
    public RpcTag.Manual? Tag { get; private set; }

    //Navigation Property
    public RpcEndpoint? Rpc { get; private set; }
}
