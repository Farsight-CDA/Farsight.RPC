using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications;

public sealed class GETById(AppDbContext dbContext) : Endpoint<GETById.Request, GETById.Response>
{
    public sealed record EnvironmentSummary(
        Guid Id,
        string Name,
        string[] Chains,
        bool EnablePublicRpcs
    );

    public sealed record ApiKeySummary(
        Guid Id,
        Guid EnvironmentId,
        string Name,
        DateTimeOffset? LastUsedAt
    );

    public sealed record ProviderSummary(
        Guid Id,
        string Name,
        int RateLimit,
        bool IsFree,
        string AddressPattern,
        int Order
    );

    public sealed record TagConditionSummary(
        RpcTagConditionMode Mode,
        RpcCapability[] Capabilities
    );

    public sealed record TagSummary(
        Guid Id,
        string Name,
        string Description,
        RpcTagType Type,
        RpcTagSelection? Selection,
        RpcTagProviderFilterMode ProviderFilterMode,
        Guid[] ProviderIds,
        TagConditionSummary[] Conditions
    );

    public sealed record CheckRequirementSummary(
        Guid TagId,
        int MinCount
    );

    public sealed record CheckSummary(
        Guid Id,
        RpcCheckSeverity Severity,
        CheckRequirementSummary[] Requirements
    );

    public sealed record Request(
        [property: RouteParam] Guid ApplicationId
    );

    public new sealed record Response(
        Guid Id,
        string Name,
        EnvironmentSummary[] Environments,
        ApiKeySummary[] ApiKeys,
        string Color,
        ProviderSummary[] Providers,
        TagSummary[] Tags,
        CheckSummary[] Checks
    );

    public override void Configure()
    {
        Get("/api/Applications/{ApplicationId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var application = await dbContext.ConsumerApplications
            .AsNoTracking()
            .Where(a => a.Id == req.ApplicationId)
            .Select(a => new { a.Id, a.Name, a.Color })
            .SingleOrDefaultAsync(ct);

        if(application is null)
        {
            ThrowError("Application not found.", 404);
        }

        var apiKeys = await dbContext.ConsumerApiKeys
            .AsNoTracking()
            .Where(k => k.ApplicationId == req.ApplicationId)
            .OrderBy(k => k.Environment!.Name)
            .ThenBy(k => k.Id)
            .Select(k => new ApiKeySummary(k.Id, k.EnvironmentId, k.Name, k.LastUsedAt))
            .ToArrayAsync(ct);

        var environments = await dbContext.ApplicationEnvironments
            .AsNoTracking()
            .Where(environment => environment.ApplicationId == req.ApplicationId)
            .OrderBy(environment => environment.Name)
            .Select(environment => new EnvironmentSummary(environment.Id, environment.Name, environment.Chains, environment.EnablePublicRpcs))
            .ToArrayAsync(ct);

        var providers = await dbContext.RpcProviders
            .AsNoTracking()
            .Where(provider => provider.ApplicationId == req.ApplicationId)
            .OrderBy(provider => provider.Order)
            .ThenBy(provider => provider.Id)
            .Select(provider => new ProviderSummary(
                provider.Id,
                provider.Name,
                provider.RateLimit,
                provider.IsFree,
                provider.AddressPattern,
                provider.Order
            ))
            .ToArrayAsync(ct);

        var tags = (await dbContext.RpcTags
            .AsNoTracking()
            .Include(tag => tag.Conditions)
            .Where(tag => tag.ApplicationId == req.ApplicationId)
            .OrderBy(tag => tag.Name)
            .ThenBy(tag => tag.Id)
            .ToArrayAsync(ct))
            .Select(tag => new TagSummary(
                tag.Id,
                tag.Name,
                tag.Description,
                tag.Type,
                (tag as RpcTag.Automatic)?.Selection,
                tag.ProviderFilterMode,
                tag.ProviderIds,
                [.. tag.Conditions!
                    .OrderBy(condition => condition.Order)
                    .Select(condition => new TagConditionSummary(condition.Mode, condition.Capabilities))]
            ))
            .ToArray();

        var checks = (await dbContext.RpcChecks
            .AsNoTracking()
            .Include(check => check.Requirements)
            .Where(check => check.ApplicationId == req.ApplicationId)
            .OrderByDescending(check => check.Severity)
            .ThenBy(check => check.Id)
            .ToArrayAsync(ct))
            .Select(check => new CheckSummary(
                check.Id,
                check.Severity,
                [.. check.Requirements!
                    .OrderBy(requirement => requirement.TagId)
                    .Select(requirement => new CheckRequirementSummary(requirement.TagId, requirement.MinCount))]
            ))
            .ToArray();

        await Send.OkAsync(new Response(
            application.Id,
            application.Name,
            environments,
            apiKeys,
            application.Color,
            providers,
            tags,
            checks
        ), ct);
    }
}
