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

public sealed class POST(AppDbContext dbContext) : Endpoint<POST.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        string Name,
        string Description,
        RpcTagType Type,
        RpcTagSelection? Selection,
        TagConditionRequest[] Conditions
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Name).ApplyNameValidation();

            RuleFor(x => x.Description).ApplyDescriptionValidation();

            RuleFor(x => x.Type)
                .IsInEnum()
                .WithMessage("Type is invalid.");

            When(
                x => x.Type == RpcTagType.Automatic,
                () => RuleFor(x => x.Selection)
                    .NotNull()
                    .WithMessage("Selection is required for automatic tags.")
                    .IsInEnum()
                    .WithMessage("Selection is invalid."));

            When(
                x => x.Type == RpcTagType.Manual,
                () => RuleFor(x => x.Selection)
                    .Null()
                    .WithMessage("Selection is only valid for automatic tags."));

            RuleFor(x => x.Conditions)
                .NotNull()
                .WithMessage("Conditions is required.")
                .SetValidator(new TagConditionRequest.Validator());
        }
    }

    public override void Configure()
    {
        Post("/api/Applications/{ApplicationId}/Tags");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        if(!await dbContext.ConsumerApplications.AnyAsync(application => application.Id == req.ApplicationId, ct))
        {
            ThrowError("Application not found.", 404);
        }

        if(await dbContext.RpcTags.AnyAsync(tag => tag.ApplicationId == req.ApplicationId && tag.Name == req.Name, ct))
        {
            ThrowError("A tag with this name already exists.", 409);
        }

        RpcTag tag = req.Type switch
        {
            RpcTagType.Manual => new RpcTag.Manual
            {
                Id = Guid.NewGuid(),
                ApplicationId = req.ApplicationId,
                Name = req.Name,
                Description = req.Description,
            },
            RpcTagType.Automatic => new RpcTag.Automatic
            {
                Id = Guid.NewGuid(),
                ApplicationId = req.ApplicationId,
                Name = req.Name,
                Description = req.Description,
                Selection = req.Selection!.Value,
            },
            _ => throw new InvalidOperationException($"Unknown tag type '{req.Type}'."),
        };

        tag.ReplaceConditions(req.Conditions.Select(static condition => (condition.Mode, condition.Capabilities)));
        dbContext.RpcTags.Add(tag);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ThrowError("A tag with this name already exists.", 409);
        }

        await Send.NoContentAsync(ct);
    }
}
