using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public sealed class RpcCheck
{
    public required Guid Id { get; init; }
    public required Guid ApplicationId { get; init; }
    public required string Name { get; set; }
    public required RpcCheckSeverity Severity { get; set; }

    //Navigation Property
    public List<RpcCheckRequirement>? Requirements { get; private set; }

    //Navigation Property
    public ConsumerApplication? Application { get; private set; }
}
