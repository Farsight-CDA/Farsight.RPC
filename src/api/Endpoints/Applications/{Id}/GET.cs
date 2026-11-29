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

    public sealed record RuleSummary(
        Guid Id,
        string Name,
        RpcCapability[] AllOf,
        RpcCapability[] AnyOf
    );

    public sealed record TagSummary(
        Guid Id,
        string Name,
        string Description,
        RpcTagType Type,
        RpcTagSelection? Selection,
        Guid[] RuleIds
    );

    public sealed record CheckRequirementSummary(
        Guid TagId,
        int MinCount
    );

    public sealed record CheckSummary(
        Guid Id,
        string Name,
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
        RuleSummary[] Rules,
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

        var rules = await dbContext.RpcRules
            .AsNoTracking()
            .Where(rule => rule.ApplicationId == req.ApplicationId)
            .OrderBy(rule => rule.Name)
            .ThenBy(rule => rule.Id)
            .Select(rule => new RuleSummary(rule.Id, rule.Name, rule.AllOf, rule.AnyOf))
            .ToArrayAsync(ct);

        var tags = (await dbContext.RpcTags
            .AsNoTracking()
            .Include(tag => tag.RuleAssignments)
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
                [.. tag.RuleAssignments!.Select(ruleAssignment => ruleAssignment.RuleId).Order()]
            ))
            .ToArray();

        var checks = (await dbContext.RpcChecks
            .AsNoTracking()
            .Include(check => check.Requirements)
            .Where(check => check.ApplicationId == req.ApplicationId)
            .OrderBy(check => check.Name)
            .ThenBy(check => check.Id)
            .ToArrayAsync(ct))
            .Select(check => new CheckSummary(
                check.Id,
                check.Name,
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
            rules,
            tags,
            checks
        ), ct);
    }
}
