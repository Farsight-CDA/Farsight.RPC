using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Tags.Rpcs;

public sealed class DELETE(AppDbContext dbContext) : Endpoint<DELETE.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid TagId,
        [property: RouteParam] Guid RpcId
    );

    public override void Configure()
    {
        Delete("/api/Applications/{ApplicationId}/Tags/{TagId}/Rpcs/{RpcId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var tag = await dbContext.RpcTags
            .AsNoTracking()
            .SingleOrDefaultAsync(tag =>
                tag.ApplicationId == req.ApplicationId &&
                tag.Id == req.TagId, ct);

        if(tag is null)
        {
            ThrowError("Tag not found.", 404);
        }

        if(tag is not RpcTag.Manual)
        {
            ThrowError("Automatic tags cannot be unassigned manually.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        int deletedRows = await dbContext.RpcTagAssignments
            .Where(assignment => assignment.TagId == req.TagId && assignment.RpcId == req.RpcId)
            .ExecuteDeleteAsync(ct);

        if(deletedRows == 0)
        {
            ThrowError("RPC is not assigned to this tag.", 404);
        }

        await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        await transaction.CommitAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
