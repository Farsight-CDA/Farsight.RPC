using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public abstract class RpcTagCondition
{
    public required Guid Id { get; init; }
    public required Guid TagId { get; init; }
    public required int Order { get; init; }
    public required RpcCapability[] Capabilities { get; init; }

    public abstract RpcTagConditionMode Mode { get; }

    //Navigation Property
    public RpcTag? Tag { get; private set; }

    public abstract bool Matches(RpcEndpoint rpc);

    public static RpcTagCondition Create(RpcTag tag, int order, RpcTagConditionMode mode, IEnumerable<RpcCapability> capabilities)
        => mode switch
        {
            RpcTagConditionMode.AllOf => new AllOf
            {
                Id = Guid.NewGuid(),
                TagId = tag.Id,
                Order = order,
                Capabilities = [.. capabilities.Order()],
            },
            RpcTagConditionMode.AnyOf => new AnyOf
            {
                Id = Guid.NewGuid(),
                TagId = tag.Id,
                Order = order,
                Capabilities = [.. capabilities.Order()],
            },
            _ => throw new InvalidOperationException($"Unknown tag condition mode '{mode}'."),
        };

    public sealed class AllOf : RpcTagCondition
    {
        public override RpcTagConditionMode Mode
            => RpcTagConditionMode.AllOf;

        public override bool Matches(RpcEndpoint rpc)
            => Capabilities.All(rpc.Capabilities.Contains);
    }

    public sealed class AnyOf : RpcTagCondition
    {
        public override RpcTagConditionMode Mode
            => RpcTagConditionMode.AnyOf;

        public override bool Matches(RpcEndpoint rpc)
            => Capabilities.Any(rpc.Capabilities.Contains);
    }
}
