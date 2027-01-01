using Farsight.Chains;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;
using System.Data;

namespace Farsight.Rpc.Api.Endpoints.Rpcs.Svm;

public sealed class GET(AppDbContext dbContext) : Endpoint<GET.Request, ApiKeySvmRpcsDto>
{
    public sealed record Request(
        [property: FromHeader(ApiKeyHeaders.API_KEY)] string ApiKey
    );

    public override void Configure()
    {
        Get("/api/Rpcs/Svm");
        AllowAnonymous();
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        // Read the version and the RPC list from the same snapshot.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var configuration = await dbContext.ConsumerApiKeys
            .Where(k => k.Key == req.ApiKey && k.Environment!.ApplicationId == k.ApplicationId)
            .Select(k => new { Key = k, k.Environment!.Chains, k.Application!.RpcConfigurationVersion })
            .SingleOrDefaultAsync(ct);

        if(configuration is null)
        {
            ThrowError("API key not found.", 403);
        }

        var key = configuration.Key;
        bool matches = RpcETag.SetAndMatch(HttpContext, key.EnvironmentId, $"svm-{configuration.RpcConfigurationVersion}");
        var response = matches ? null : await LoadAsync(key, configuration.Chains, ct);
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

    private async Task<ApiKeySvmRpcsDto> LoadAsync(ConsumerApiKey key, string[] chains, CancellationToken ct)
    {
        string[] svmChains = [.. chains.Where(SvmChainRegistry.IsRegisteredChain)];

        var rpcs = await dbContext.Rpcs
            .AsNoTracking()
            .Where(rpc => rpc.ApplicationId == key.ApplicationId && rpc.EnvironmentId == key.EnvironmentId && svmChains.Contains(rpc.Chain))
            .OrderBy(rpc => rpc.Chain)
            .ThenBy(rpc => rpc.Order)
            .ThenBy(rpc => rpc.Id)
            .ToArrayAsync(ct);

        var allProviders = await dbContext.RpcProviders
            .AsNoTracking()
            .Where(provider => provider.ApplicationId == key.ApplicationId)
            .ToArrayAsync(ct);

        var matcher = new RpcProviderMatcher(allProviders);
        var matchedRpcs = rpcs
            .Select(rpc => (Rpc: rpc, Provider: matcher.Resolve(rpc.Address)))
            .ToArray();

        var responseRpcs = matchedRpcs
            .GroupBy(static item => item.Rpc.Chain)
            .ToDictionary(
                static group => group.Key,
                static group => group
                    .Select(static item => new SvmRpcEndpointDto
                    {
                        Id = item.Rpc.Id,
                        Address = item.Rpc.Address,
                        ProviderId = item.Provider.Id,
                        Order = item.Rpc.Order,
                    })
                    .ToImmutableArray()
            );

        var providers = matchedRpcs
            .Select(static item => item.Provider)
            .DistinctBy(static provider => provider.Id)
            .OrderBy(static provider => provider.Name, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        return new ApiKeySvmRpcsDto(responseRpcs, providers);
    }
}
