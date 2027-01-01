using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Farsight.Rpc.Api.Endpoints.Applications.Tags;

public sealed class PUT(AppDbContext dbContext) : Endpoint<PUT.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid TagId,
        string? Name,
        string? Description,
        RpcTagSelection? Selection,
        RpcTagProviderFilterMode? ProviderFilterMode,
        Guid[]? ProviderIds,
        TagConditionRequest[]? Conditions
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            When(
                x => x.Name is not null,
                () => RuleFor(x => x.Name!).ApplyNameValidation());

            When(
                x => x.Description is not null,
                () => RuleFor(x => x.Description).ApplyDescriptionValidation());

            When(
                x => x.Selection is not null,
                () => RuleFor(x => x.Selection!.Value)
                    .IsInEnum()
                    .WithMessage("Selection is invalid."));

            When(
                x => x.ProviderFilterMode is not null,
                () => RuleFor(x => x.ProviderFilterMode!.Value)
                    .IsInEnum()
                    .WithMessage("Provider filter mode is invalid."));

            When(
                x => x.ProviderIds is not null,
                () => RuleFor(x => x.ProviderIds!)
                    .Cascade(CascadeMode.Stop)
                    .Must(static ids => ids.All(id => id != Guid.Empty))
                    .WithMessage("Provider IDs must not contain empty GUIDs.")
                    .Must(static ids => ids.Distinct().Count() == ids.Length)
                    .WithMessage("Provider IDs must not contain duplicates."));

            When(
                x => x.Conditions is not null,
                () => RuleFor(x => x.Conditions!).SetValidator(new TagConditionRequest.Validator()));
        }
    }

    public override void Configure()
    {
        Put("/api/Applications/{ApplicationId}/Tags/{TagId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var tag = await dbContext.RpcTags
            .Include(tag => tag.Conditions)
            .SingleOrDefaultAsync(tag =>
                tag.ApplicationId == req.ApplicationId &&
                tag.Id == req.TagId, ct);

        if(tag is null)
        {
            ThrowError("Tag not found.", 404);
        }

        if(req.Name is not null)
        {
            tag.Name = req.Name;
        }

        if(req.Description is not null)
        {
            tag.Description = req.Description;
        }

        if(req.Selection is RpcTagSelection selection)
        {
            var automaticTag = tag as RpcTag.Automatic;
            if(automaticTag is null)
            {
                ThrowError("Selection is only valid for automatic tags.");
            }

            automaticTag.Selection = selection;
        }

        if(req.ProviderFilterMode is not null || req.ProviderIds is not null)
        {
            var nextMode = req.ProviderFilterMode ?? tag.ProviderFilterMode;
            var nextProviderIds = nextMode == RpcTagProviderFilterMode.Any
                ? (req.ProviderIds ?? [])
                : (req.ProviderIds ?? tag.ProviderIds);

            if(nextMode == RpcTagProviderFilterMode.Any && nextProviderIds.Length > 0)
            {
                ThrowError("Provider IDs must be empty when provider filter mode is Any.");
            }

            if(nextMode != RpcTagProviderFilterMode.Any && nextProviderIds.Length == 0)
            {
                ThrowError("Select at least one provider for this provider filter.");
            }

            if(nextProviderIds.Length > 0 && !await dbContext.AllProvidersExistAsync(req.ApplicationId, [.. nextProviderIds], ct))
            {
                ThrowError("One or more RPC providers were not found.", 404);
            }

            tag.SetProviderFilter(nextMode, nextProviderIds);
        }

        if(req.Conditions is not null)
        {
            tag.ReplaceConditions(req.Conditions.Select(static condition => (condition.Mode, condition.Capabilities)));
        }

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            if(await dbContext.SaveChangesAsync(ct) > 0)
            {
                await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
            }

            await transaction.CommitAsync(ct);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ThrowError("A tag with this name already exists.", 409);
        }

        await Send.NoContentAsync(ct);
    }
}
