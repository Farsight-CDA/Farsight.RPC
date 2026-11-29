using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public sealed class RpcRule
{
    public required Guid Id { get; init; }
    public required Guid ApplicationId { get; init; }
    public required string Name { get; set; }
    public required RpcCapability[] AllOf { get; set; }
    public required RpcCapability[] AnyOf { get; set; }

    //Navigation Property
    public ConsumerApplication? Application { get; private set; }

    public bool Matches(RpcEndpoint rpc)
        => AllOf.All(rpc.Capabilities.Contains)
            && (AnyOf.Length == 0 || AnyOf.Any(rpc.Capabilities.Contains));
}
