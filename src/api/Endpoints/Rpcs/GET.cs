using Farsight.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Endpoints.Rpcs;

public sealed class GET(AppDbContext dbContext, PublicRpcRegistry publicRpcRegistry) : Endpoint<GET.Request, ApiKeyRpcsDto>
{
    public sealed record Request(
        [property: FromHeader(ApiKeyHeaders.API_KEY)] string ApiKey
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.ApiKey)
                .NotNull()
                .WithMessage("API key is required.");
        }
    }

    public override void Configure()
    {
        Get("/api/Rpcs");
        AllowAnonymous();
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var key = await dbContext.ConsumerApiKeys
            .Where(k => k.Key == req.ApiKey)
            .SingleOrDefaultAsync(ct);

        if(key is null)
        {
            ThrowError("API key not found.", 403);
        }

        var environment = await dbContext.ApplicationEnvironments
            .AsNoTracking()
            .Where(environment => environment.ApplicationId == key.ApplicationId && environment.Id == key.EnvironmentId)
            .Select(environment => new { environment.Chains, environment.EnablePublicRpcs })
            .SingleAsync(ct);

        var rpcs = (await dbContext.Rpcs
            .AsNoTracking()
            .Where(rpc => rpc.ApplicationId == key.ApplicationId && rpc.EnvironmentId == key.EnvironmentId && environment.Chains.Contains(rpc.Chain))
            .OrderBy(rpc => rpc.Chain)
            .ThenBy(rpc => rpc.Order)
            .ThenBy(rpc => rpc.Id)
            .ToArrayAsync(ct))
            .AsImmutable();

        var tags = (await dbContext.RpcTags
            .AsNoTracking()
            .IncludeResolutionData()
            .Where(tag => tag.ApplicationId == key.ApplicationId)
            .ToArrayAsync(ct))
            .AsImmutable();

        var tagsByRpcId = RpcTagResolution.ResolveTagsByRpcId(tags, rpcs);

        var allProviders = await dbContext.RpcProviders
            .AsNoTracking()
            .ToArrayAsync(ct);

        var providerMatcher = new RpcProviderMatcher(allProviders);
        var providersByRpcId = rpcs.ToDictionary(static rpc => rpc.Id, rpc => providerMatcher.Resolve(rpc.Address));

        var providers = providersByRpcId.Values
            .Select(static provider => provider is null
                ? RpcProviderMatcher.PublicFallback
                : new RpcProviderDto(provider.Id, provider.Name, provider.RateLimit))
            .DistinctBy(static provider => provider.Id)
            .OrderBy(static provider => provider.Name, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var errorGroups = (await dbContext.RpcErrorGroups
            .AsNoTracking()
            .OrderBy(group => group.Name)
            .Select(group => new RpcErrorGroupDto(group.Id, group.Name, group.Action, group.Errors))
            .ToArrayAsync(ct))
            .AsImmutable();

        key.LastUsedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(ct);

        var responseRpcs = rpcs
            .GroupBy(rpc => rpc.Chain)
            .ToDictionary(
                group => group.Key,
                group => group.Select(rpc => MapRpc(
                    rpc,
                    providersByRpcId[rpc.Id]?.Id ?? RpcProviderMatcher.PublicFallback.Id,
                    tagsByRpcId[rpc.Id]
                )).ToImmutableArray()
            );

        var publicRpcsState = environment.EnablePublicRpcs
            ? publicRpcRegistry.State
            : PublicRpcRegistryState.Disabled.Instance;
        var readyPublicRpcs = publicRpcsState as PublicRpcRegistryState.Ready;

        var publicRpcs = readyPublicRpcs is null
            ? []
            : environment.Chains
                .Select(chain => new { Chain = chain, Rpcs = readyPublicRpcs.GetRpcs(chain) })
                .Where(group => group.Rpcs.Length > 0)
                .ToDictionary(group => group.Chain, group => group.Rpcs);

        await Send.OkAsync(new ApiKeyRpcsDto(
            responseRpcs,
            publicRpcs,
            publicRpcsState.Status,
            readyPublicRpcs?.UpdatedAt,
            providers,
            errorGroups
        ), ct);
    }

    private static RpcEndpointDto MapRpc(RpcEndpoint rpc, Guid providerId, IEnumerable<RpcTag> tags)
        => new()
        {
            Id = rpc.Id,
            Address = rpc.Address,
            ProviderId = providerId,
            Capabilities = rpc.Capabilities,
            EthGetLogsLimit = rpc.EthGetLogsLimit,
            Order = rpc.Order,
            Tags = [.. tags.Select(static tag => tag.Name).Order(StringComparer.Ordinal)],
        };
}
