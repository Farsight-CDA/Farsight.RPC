using Farsight.Chains;
using Farsight.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;
using System.Data;

namespace Farsight.Rpc.Api.Endpoints.Rpcs;

public sealed class GET(AppDbContext dbContext, PublicRpcRegistry publicRpcRegistry) : Endpoint<GET.Request, ApiKeyEvmRpcsDto>
{
    public sealed record Request(
        [property: FromHeader(ApiKeyHeaders.API_KEY)] string ApiKey
    );

    public override void Configure()
    {
        Get("/api/Rpcs");
        AllowAnonymous();
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        // Read the version and the RPC list from the same snapshot.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var configuration = await dbContext.ConsumerApiKeys
            .Where(k => k.Key == req.ApiKey && k.Environment!.ApplicationId == k.ApplicationId)
            .Select(k => new { Key = k, k.Environment!.Chains, k.Environment.EnablePublicRpcs, k.Application!.RpcConfigurationVersion })
            .SingleOrDefaultAsync(ct);

        if(configuration is null)
        {
            ThrowError("API key not found.", 403);
        }

        var key = configuration.Key;
        var state = configuration.EnablePublicRpcs ? publicRpcRegistry.State : PublicRpcRegistryState.Disabled.Instance;
        string registryVersion = state is PublicRpcRegistryState.Ready ready ? ready.UpdatedAt.UtcTicks.ToString() : state.Status.ToString();
        bool matches = RpcETag.SetAndMatch(HttpContext, key.EnvironmentId, $"evm-{configuration.RpcConfigurationVersion}-{registryVersion}");
        var response = matches ? null : await LoadAsync(key, configuration.Chains, state, ct);
        await transaction.CommitAsync(ct);

        // Update usage outside the snapshot to avoid conflicts between concurrent requests.
        key.LastUsedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(ct);

        if(response is null)
        {
            await Send.NotModifiedAsync(ct);
            return;
        }

        await Send.OkAsync(response, ct);
    }

    private async Task<ApiKeyEvmRpcsDto> LoadAsync(
        ConsumerApiKey key, string[] chains, PublicRpcRegistryState publicRpcsState, CancellationToken ct
    )
    {
        string[] evmChains = [.. chains.Where(EvmChainRegistry.IsRegisteredChain)];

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

        var responseRpcs = resolvedRpcs
            .GroupBy(static item => item.Rpc.Chain)
            .ToDictionary(
                static group => group.Key,
                static group => group.Select(MapRpc).ToImmutableArray()
            );

        var readyPublicRpcs = publicRpcsState as PublicRpcRegistryState.Ready;

        var publicRpcs = readyPublicRpcs is null
            ? []
            : evmChains
                .Select(chain => new { Chain = chain, Rpcs = readyPublicRpcs.GetRpcs(chain) })
                .Where(group => group.Rpcs.Length > 0)
                .ToDictionary(group => group.Chain, group => group.Rpcs);

        return new ApiKeyEvmRpcsDto(
            responseRpcs,
            publicRpcs,
            publicRpcsState.Status,
            readyPublicRpcs?.UpdatedAt,
            providers,
            errorGroups
        );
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
