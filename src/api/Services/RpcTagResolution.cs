using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Services;

public static class RpcTagResolution
{
    extension(IQueryable<RpcTag> tags)
    {
        public IQueryable<RpcTag> IncludeResolutionData()
            => tags
                .Include(static tag => tag.RuleAssignments!)
                    .ThenInclude(static ruleAssignment => ruleAssignment.Rule)
                .Include(static tag => ((RpcTag.Manual) tag).RpcAssignments)
                .AsSplitQuery();
    }

    public static ILookup<Guid, RpcTag> ResolveTagsByRpcId(ImmutableArray<RpcTag> tags, ImmutableArray<RpcEndpoint> environmentRpcs)
        => tags
            .SelectMany(tag => tag.SelectRpcs(environmentRpcs).Select(rpc => (RpcId: rpc.Id, Tag: tag)))
            .ToLookup(static entry => entry.RpcId, static entry => entry.Tag);

    public static ILookup<Guid, RpcTag.Manual> ResolveInvalidManualTagsByRpcId(ImmutableArray<RpcTag> tags, ImmutableArray<RpcEndpoint> environmentRpcs)
        => tags
            .OfType<RpcTag.Manual>()
            .SelectMany(tag => tag.SelectInvalidRpcs(environmentRpcs).Select(rpc => (RpcId: rpc.Id, Tag: tag)))
            .ToLookup(static entry => entry.RpcId, static entry => entry.Tag);
}
