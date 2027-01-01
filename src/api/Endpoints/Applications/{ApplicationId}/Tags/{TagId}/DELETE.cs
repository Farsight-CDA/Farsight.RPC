using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Tags;

public sealed class DELETE(AppDbContext dbContext) : Endpoint<DELETE.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid TagId
    );

    public override void Configure()
    {
        Delete("/api/Applications/{ApplicationId}/Tags/{TagId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        int usingCheckCount = await dbContext.RpcChecks
            .CountAsync(check =>
                check.ApplicationId == req.ApplicationId &&
                check.Requirements!.Any(requirement => requirement.TagId == req.TagId), ct);

        if(usingCheckCount > 0)
        {
            ThrowError($"Tag is used by {usingCheckCount} check{(usingCheckCount == 1 ? "" : "s")}.", 409);
        }

        int deletedRows = await dbContext.RpcTags
            .Where(tag =>
                tag.ApplicationId == req.ApplicationId &&
                tag.Id == req.TagId)
            .ExecuteDeleteAsync(ct);

        if(deletedRows == 0)
        {
            ThrowError("Tag not found.", 404);
        }

        await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        await transaction.CommitAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
