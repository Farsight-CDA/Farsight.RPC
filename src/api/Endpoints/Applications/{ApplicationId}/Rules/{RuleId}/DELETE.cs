using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Rules;

public sealed class DELETE(AppDbContext dbContext) : Endpoint<DELETE.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid RuleId
    );

    public override void Configure()
    {
        Delete("/api/Applications/{ApplicationId}/Rules/{RuleId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        string[] usingTags = await dbContext.RpcTags
            .Where(tag =>
                tag.ApplicationId == req.ApplicationId &&
                tag.RuleAssignments!.Any(ruleAssignment => ruleAssignment.RuleId == req.RuleId))
            .OrderBy(tag => tag.Name)
            .Select(tag => tag.Name)
            .ToArrayAsync(ct);

        if(usingTags.Length > 0)
        {
            ThrowError($"Rule is used by tags: {String.Join(", ", usingTags)}.", 409);
        }

        int deletedRows = await dbContext.RpcRules
            .Where(rule =>
                rule.ApplicationId == req.ApplicationId &&
                rule.Id == req.RuleId)
            .ExecuteDeleteAsync(ct);

        if(deletedRows == 0)
        {
            ThrowError("Rule not found.", 404);
        }

        await transaction.CommitAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
