using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Providers;

public sealed class DELETE(AppDbContext dbContext) : Endpoint<DELETE.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid ProviderId
    );

    public override void Configure()
    {
        Delete("/api/Applications/{ApplicationId}/Providers/{ProviderId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        int usingTagCount = await dbContext.RpcTags
            .CountAsync(tag =>
                tag.ApplicationId == req.ApplicationId &&
                tag.ProviderIds.Contains(req.ProviderId), ct);

        if(usingTagCount > 0)
        {
            ThrowError($"Provider is used by {usingTagCount} tag{(usingTagCount == 1 ? "" : "s")}.", 409);
        }

        int deletedRows = await dbContext.RpcProviders
            .Where(provider =>
                provider.ApplicationId == req.ApplicationId &&
                provider.Id == req.ProviderId)
            .ExecuteDeleteAsync(ct);

        if(deletedRows == 0)
        {
            ThrowError("RPC provider not found.", 404);
        }

        await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        await transaction.CommitAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
