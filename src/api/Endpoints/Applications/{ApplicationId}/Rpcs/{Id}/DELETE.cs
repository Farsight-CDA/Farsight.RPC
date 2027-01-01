using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Rpcs;

public sealed class DELETE(AppDbContext dbContext) : Endpoint<DELETE.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid RpcId
    );

    public override void Configure()
    {
        Delete("/api/Applications/{ApplicationId}/Rpcs/{RpcId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        int deletedRows = await dbContext.Rpcs
            .Where(rpc => rpc.ApplicationId == req.ApplicationId && rpc.Id == req.RpcId)
            .ExecuteDeleteAsync(ct);

        if(deletedRows == 0)
        {
            ThrowError("RPC not found.", 404);
        }

        await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        await transaction.CommitAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
