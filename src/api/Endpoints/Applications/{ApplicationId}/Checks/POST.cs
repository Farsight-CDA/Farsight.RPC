using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Checks;

public sealed class POST(AppDbContext dbContext) : Endpoint<POST.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        string Name,
        RpcCheckSeverity Severity,
        CheckRequirementRequest[] Requirements
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Name).ApplyNameValidation();

            RuleFor(x => x.Severity)
                .IsInEnum()
                .WithMessage("Severity is invalid.");

            RuleFor(x => x.Requirements)
                .NotNull()
                .WithMessage("Requirements is required.")
                .SetValidator(new CheckRequirementRequest.Validator());
        }
    }

    public override void Configure()
    {
        Post("/api/Applications/{ApplicationId}/Checks");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        if(!await dbContext.ConsumerApplications.AnyAsync(application => application.Id == req.ApplicationId, ct))
        {
            ThrowError("Application not found.", 404);
        }

        if(!await dbContext.AllTagsExistAsync(req.ApplicationId, [.. req.Requirements.Select(static requirement => requirement.TagId)], ct))
        {
            ThrowError("Tag not found.", 404);
        }

        var check = new RpcCheck
        {
            Id = Guid.NewGuid(),
            ApplicationId = req.ApplicationId,
            Name = req.Name,
            Severity = req.Severity,
        };

        dbContext.RpcCheckRequirements.AddRange(req.Requirements.Select(requirement => new RpcCheckRequirement
        {
            CheckId = check.Id,
            TagId = requirement.TagId,
            MinCount = requirement.MinCount,
        }));
        dbContext.RpcChecks.Add(check);

        await dbContext.SaveChangesAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
