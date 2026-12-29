using Farsight.Chains;
using Farsight.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Endpoints.Rpcs;

public sealed class GET(AppDbContext dbContext, PublicRpcRegistry publicRpcRegistry) : Endpoint<GET.Request, ApiKeyEvmRpcsDto>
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

        string[] evmChains = [.. environment.Chains.Where(EvmChainRegistry.IsRegisteredChain)];

        var rpcs = await dbContext.Rpcs
            .AsNoTracking()
            .Where(rpc => rpc.ApplicationId == key.ApplicationId && rpc.EnvironmentId == key.EnvironmentId && evmChains.Contains(rpc.Chain))
            .OrderBy(rpc => rpc.Chain)
            .ThenBy(rpc => rpc.Order)
            .ThenBy(rpc => rpc.Id)
            .ToArrayAsync(ct);

        var allProviders = await dbContext.RpcProviders
            .AsNoTracking()
            .Where(provider => provider.ApplicationId == key.ApplicationId)
            .ToArrayAsync(ct);

        var tags = await dbContext.RpcTags
            .AsNoTracking()
            .IncludeResolutionData()
            .Where(tag => tag.ApplicationId == key.ApplicationId)
            .ToArrayAsync(ct);

        var resolvedRpcs = RpcResolution.Resolve(rpcs, allProviders, tags);

        var providers = resolvedRpcs
            .Select(static item => item.Provider)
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

        var responseRpcs = resolvedRpcs
            .GroupBy(static item => item.Rpc.Chain)
            .ToDictionary(
                static group => group.Key,
                static group => group.Select(MapRpc).ToImmutableArray()
            );

        var publicRpcsState = environment.EnablePublicRpcs
            ? publicRpcRegistry.State
            : PublicRpcRegistryState.Disabled.Instance;
        var readyPublicRpcs = publicRpcsState as PublicRpcRegistryState.Ready;

        var publicRpcs = readyPublicRpcs is null
            ? []
            : evmChains
                .Select(chain => new { Chain = chain, Rpcs = readyPublicRpcs.GetRpcs(chain) })
                .Where(group => group.Rpcs.Length > 0)
                .ToDictionary(group => group.Chain, group => group.Rpcs);

        await Send.OkAsync(new ApiKeyEvmRpcsDto(
            responseRpcs,
            publicRpcs,
            publicRpcsState.Status,
            readyPublicRpcs?.UpdatedAt,
            providers,
            errorGroups
        ), ct);
    }

    private static EvmRpcEndpointDto MapRpc(RpcResolution.ResolvedRpc item)
        => new()
        {
            Id = item.Rpc.Id,
            Address = item.Rpc.Address,
            ProviderId = item.Provider.Id,
            Capabilities = item.Rpc.Capabilities,
            EthGetLogsLimit = item.Rpc.EthGetLogsLimit,
            Order = item.Rpc.Order,
            Tags = [.. item.Tags.Select(static tag => tag.Name).Order(StringComparer.Ordinal)],
        };
}
