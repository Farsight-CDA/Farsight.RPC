using Farsight.Chains;
using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Tags.Rpcs;

public sealed class PUT(AppDbContext dbContext) : Endpoint<PUT.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid TagId,
        [property: RouteParam] Guid RpcId
    );

    public override void Configure()
    {
        Put("/api/Applications/{ApplicationId}/Tags/{TagId}/Rpcs/{RpcId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var tag = await dbContext.RpcTags
            .IncludeResolutionData()
            .SingleOrDefaultAsync(tag =>
                tag.ApplicationId == req.ApplicationId &&
                tag.Id == req.TagId, ct
            );

        if(tag is null)
        {
            ThrowError("Tag not found.", 404);
        }

        if(tag is not RpcTag.Manual manualTag)
        {
            ThrowError("Automatic tags cannot be assigned manually.");
            return;
        }

        var rpc = await dbContext.Rpcs.SingleOrDefaultAsync(rpc =>
            rpc.ApplicationId == req.ApplicationId &&
            rpc.Id == req.RpcId, ct);

        if(rpc is null)
        {
            ThrowError("RPC not found.", 404);
        }

        if(!EvmChainRegistry.IsRegisteredChain(rpc.Chain))
        {
            ThrowError("Tags are only supported for EVM chains.");
        }

        var providers = await dbContext.RpcProviders
            .AsNoTracking()
            .Where(provider => provider.ApplicationId == req.ApplicationId)
            .ToArrayAsync(ct);

        var matchedProvider = new RpcProviderMatcher(providers).Resolve(rpc.Address);

        if(!manualTag.Matches(rpc, matchedProvider.Id))
        {
            var failingConditions = new List<string>();
            if(manualTag.ProviderFilterMode == RpcTagProviderFilterMode.Only && !manualTag.ProviderIds.Contains(matchedProvider.Id))
            {
                var providerNames = providers.ToDictionary(static provider => provider.Id, static provider => provider.Name);
                providerNames[RpcProviderMatcher.PublicFallback.Id] = RpcProviderMatcher.PublicFallback.Name;
                failingConditions.Add($"provider must be one of {String.Join(", ", manualTag.ProviderIds.Select(id => providerNames.GetValueOrDefault(id, "unknown")))}");
            }
            else if(manualTag.ProviderFilterMode == RpcTagProviderFilterMode.Except && manualTag.ProviderIds.Contains(matchedProvider.Id))
            {
                failingConditions.Add($"provider {matchedProvider.Name} is excluded");
            }

            failingConditions.AddRange(manualTag.Conditions!
                .Where(condition => !condition.Matches(rpc))
                .OrderBy(condition => condition.Order)
                .Select(condition => condition switch
                {
                    RpcTagCondition.AllOf => $"missing {String.Join(", ", condition.Capabilities.Except(rpc.Capabilities))}",
                    RpcTagCondition.AnyOf => $"needs one of {String.Join(", ", condition.Capabilities)}",
                    _ => throw new InvalidOperationException($"Unknown tag condition mode '{condition.Mode}'."),
                }));

            ThrowError($"RPC does not satisfy the tag conditions: {String.Join("; ", failingConditions)}.");
        }

        manualTag.Assign(rpc);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        if(await dbContext.SaveChangesAsync(ct) > 0)
        {
            await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        }

        await transaction.CommitAsync(ct);

        await Send.NoContentAsync(ct);
    }
}
