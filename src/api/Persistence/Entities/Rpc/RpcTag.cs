using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public abstract class RpcTag
{
    public required Guid Id { get; init; }
    public required Guid ApplicationId { get; init; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required RpcTagProviderFilterMode ProviderFilterMode { get; set; }
    public required Guid[] ProviderIds { get; set; }

    public abstract RpcTagType Type { get; }

    //Navigation Property
    public List<RpcTagCondition>? Conditions { get; private set; }

    //Navigation Property
    public ConsumerApplication? Application { get; private set; }

    public abstract IEnumerable<RpcEndpoint> SelectRpcs(IEnumerable<(RpcEndpoint Rpc, Guid ProviderId)> rpcs);

    public bool Matches(RpcEndpoint rpc, Guid providerId)
        => ProviderFilterMode switch
        {
            RpcTagProviderFilterMode.Any => true,
            RpcTagProviderFilterMode.Only => ProviderIds.Contains(providerId),
            RpcTagProviderFilterMode.Except => !ProviderIds.Contains(providerId),
            _ => throw new InvalidOperationException($"Unknown provider filter mode '{ProviderFilterMode}'."),
        } && Conditions!.All(condition => condition.Matches(rpc));

    public void SetProviderFilter(RpcTagProviderFilterMode mode, IEnumerable<Guid> providerIds)
    {
        ProviderFilterMode = mode;
        ProviderIds = mode == RpcTagProviderFilterMode.Any
            ? []
            : [.. providerIds.Distinct().Order()];
    }

    public void ReplaceConditions(IEnumerable<(RpcTagConditionMode Mode, RpcCapability[] Capabilities)> conditions)
    {
        Conditions ??= [];
        Conditions.Clear();
        Conditions.AddRange(conditions.Select((condition, order) => RpcTagCondition.Create(this, order, condition.Mode, condition.Capabilities)));
    }

    public sealed class Manual : RpcTag
    {
        public override RpcTagType Type
            => RpcTagType.Manual;

        //Navigation Property
        public List<RpcTagAssignment>? RpcAssignments { get; private set; }

        private bool IsAssigned(RpcEndpoint rpc)
            => RpcAssignments!.Any(assignment => assignment.RpcId == rpc.Id);

        public void Assign(RpcEndpoint rpc)
        {
            if(rpc.ApplicationId != ApplicationId)
            {
                throw new InvalidOperationException("Tagged RPCs must belong to the tag application.");
            }

            if(!IsAssigned(rpc))
            {
                RpcAssignments!.Add(new RpcTagAssignment
                {
                    TagId = Id,
                    RpcId = rpc.Id,
                });
            }
        }

        // Assigned RPCs that no longer satisfy the tag conditions keep their assignment but do not carry the tag.
        public IEnumerable<RpcEndpoint> SelectInvalidRpcs(IEnumerable<(RpcEndpoint Rpc, Guid ProviderId)> rpcs)
            => rpcs
                .Where(entry => IsAssigned(entry.Rpc) && !Matches(entry.Rpc, entry.ProviderId))
                .Select(static entry => entry.Rpc);

        public override IEnumerable<RpcEndpoint> SelectRpcs(IEnumerable<(RpcEndpoint Rpc, Guid ProviderId)> rpcs)
            => rpcs
                .Where(entry => IsAssigned(entry.Rpc) && Matches(entry.Rpc, entry.ProviderId))
                .Select(static entry => entry.Rpc);
    }

    public sealed class Automatic : RpcTag
    {
        public override RpcTagType Type
            => RpcTagType.Automatic;

        public required RpcTagSelection Selection { get; set; }

        public override IEnumerable<RpcEndpoint> SelectRpcs(IEnumerable<(RpcEndpoint Rpc, Guid ProviderId)> rpcs)
        {
            var matchingRpcs = rpcs
                .Where(entry => Matches(entry.Rpc, entry.ProviderId))
                .Select(static entry => entry.Rpc);

            return Selection switch
            {
                RpcTagSelection.All => matchingRpcs,
                RpcTagSelection.First => matchingRpcs
                    .GroupBy(static rpc => (rpc.EnvironmentId, rpc.Chain))
                    .Select(static chainRpcs => chainRpcs.MinBy(static rpc => rpc.Order)!),
                _ => throw new InvalidOperationException($"Unknown tag selection '{Selection}'."),
            };
        }
    }
}
