using Farsight.Chains;
using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Services;

public static class RpcResolution
{
    public sealed record ResolvedRpc(
        RpcEndpoint Rpc,
        RpcProviderDto Provider,
        ImmutableArray<RpcTag> Tags,
        ImmutableArray<RpcTag.Manual> InvalidManualTags
    );

    extension(IQueryable<RpcTag> tags)
    {
        public IQueryable<RpcTag> IncludeResolutionData()
            => tags
                .Include(static tag => tag.Conditions)
                .Include(static tag => ((RpcTag.Manual) tag).RpcAssignments)
                .AsSplitQuery();
    }

    public static ImmutableArray<ResolvedRpc> Resolve(
        IEnumerable<RpcEndpoint> rpcs,
        IEnumerable<RpcProvider> providers,
        IEnumerable<RpcTag> tags
    )
    {
        var matcher = new RpcProviderMatcher(providers);
        var matchedRpcs = rpcs
            .Select(rpc => (Rpc: rpc, Provider: matcher.Resolve(rpc.Address)))
            .ToArray();

        var tagInputs = matchedRpcs
            .Where(static item => EvmChainRegistry.IsRegisteredChain(item.Rpc.Chain))
            .Select(static item => (item.Rpc, ProviderId: item.Provider.Id))
            .ToArray();

        var tagList = tags as IReadOnlyCollection<RpcTag> ?? [.. tags];

        var tagsByRpcId = tagList
            .SelectMany(tag => tag.SelectRpcs(tagInputs).Select(rpc => (RpcId: rpc.Id, Tag: tag)))
            .ToLookup(static entry => entry.RpcId, static entry => entry.Tag);

        var invalidManualTagsByRpcId = tagList
            .OfType<RpcTag.Manual>()
            .SelectMany(tag => tag.SelectInvalidRpcs(tagInputs).Select(rpc => (RpcId: rpc.Id, Tag: tag)))
            .ToLookup(static entry => entry.RpcId, static entry => entry.Tag);

        return [.. matchedRpcs.Select(item => new ResolvedRpc(
            item.Rpc,
            item.Provider,
            [.. tagsByRpcId[item.Rpc.Id]],
            [.. invalidManualTagsByRpcId[item.Rpc.Id]]
        ))];
    }
}
