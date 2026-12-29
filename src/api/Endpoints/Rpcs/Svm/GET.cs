using Farsight.Chains;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Endpoints.Rpcs.Svm;

public sealed class GET(AppDbContext dbContext) : Endpoint<GET.Request, ApiKeySvmRpcsDto>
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
        Get("/api/Rpcs/Svm");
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

        string[] environmentChains = await dbContext.ApplicationEnvironments
            .AsNoTracking()
            .Where(environment => environment.ApplicationId == key.ApplicationId && environment.Id == key.EnvironmentId)
            .Select(environment => environment.Chains)
            .SingleAsync(ct);

        string[] svmChains = [.. environmentChains.Where(SvmChainRegistry.IsRegisteredChain)];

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

        key.LastUsedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(ct);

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

        await Send.OkAsync(new ApiKeySvmRpcsDto(responseRpcs, providers), ct);
    }
}
