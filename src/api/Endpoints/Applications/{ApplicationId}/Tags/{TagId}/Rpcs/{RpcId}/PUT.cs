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

        string[] failingConditions = [.. manualTag.Conditions!
            .Where(condition => !condition.Matches(rpc))
            .OrderBy(condition => condition.Order)
            .Select(condition => condition switch
            {
                RpcTagCondition.AllOf => $"missing {String.Join(", ", condition.Capabilities.Except(rpc.Capabilities))}",
                RpcTagCondition.AnyOf => $"needs one of {String.Join(", ", condition.Capabilities)}",
                _ => throw new InvalidOperationException($"Unknown tag condition mode '{condition.Mode}'."),
            })];

        if(failingConditions.Length > 0)
        {
            ThrowError($"RPC does not satisfy the tag conditions: {String.Join("; ", failingConditions)}.");
        }

        manualTag.Assign(rpc);

        await dbContext.SaveChangesAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
