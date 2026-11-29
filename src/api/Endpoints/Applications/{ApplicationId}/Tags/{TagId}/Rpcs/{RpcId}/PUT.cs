using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Api.Services;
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

        string[] failingRules = [.. manualTag.RuleAssignments!
            .Select(ruleAssignment => ruleAssignment.Rule!)
            .Where(rule => !rule.Matches(rpc))
            .Select(rule => rule.Name)
            .Order(StringComparer.Ordinal)];
        if(failingRules.Length > 0)
        {
            ThrowError($"RPC does not satisfy the tag rules: {String.Join(", ", failingRules)}.");
        }

        manualTag.Assign(rpc);

        await dbContext.SaveChangesAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
