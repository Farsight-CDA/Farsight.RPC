using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Providers.Order;

public sealed class PUT(AppDbContext dbContext) : Endpoint<PUT.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        Guid[] ProviderIds
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.ProviderIds)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage("Provider IDs are required.")
                .Must(static ids => ids.All(id => id != Guid.Empty))
                .WithMessage("Provider IDs must not be empty GUIDs.")
                .Must(static ids => ids.Distinct().Count() == ids.Length)
                .WithMessage("Provider IDs must not contain duplicates.");
        }
    }

    public override void Configure()
    {
        Put("/api/Applications/{ApplicationId}/Providers/Order");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        if(!await dbContext.ConsumerApplications.AnyAsync(application => application.Id == req.ApplicationId, ct))
        {
            ThrowError("Application not found.", 404);
        }

        var existingIds = await dbContext.RpcProviders
            .AsNoTracking()
            .Where(provider => provider.ApplicationId == req.ApplicationId)
            .Select(static provider => provider.Id)
            .ToArrayAsync(ct);

        if(req.ProviderIds.Length != existingIds.Length || !req.ProviderIds.ToHashSet().SetEquals(existingIds))
        {
            ThrowError("Provider IDs must contain every RPC provider configured for this application exactly once.");
        }

        if(req.ProviderIds.Length == 0)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        int resetRows = await dbContext.RpcProviders
            .Where(provider => provider.ApplicationId == req.ApplicationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(provider => provider.Order, provider => -provider.Order - 1), ct);

        if(resetRows != req.ProviderIds.Length)
        {
            ThrowError("Providers changed while their order was being updated.", 409);
        }

        int updatedRows = await dbContext.Database.ExecuteSqlAsync($"""
            UPDATE "RpcProviders" AS provider
            SET "Order" = ordering."Position"::integer - 1
            FROM unnest({req.ProviderIds}) WITH ORDINALITY AS ordering("Id", "Position")
            WHERE provider."Id" = ordering."Id"
              AND provider."ApplicationId" = {req.ApplicationId};
            """, ct);

        if(updatedRows != req.ProviderIds.Length)
        {
            ThrowError("Providers changed while their order was being updated.", 409);
        }

        await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        await transaction.CommitAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
