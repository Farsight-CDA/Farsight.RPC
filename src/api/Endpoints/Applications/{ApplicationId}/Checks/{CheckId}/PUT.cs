using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Checks;

public sealed class PUT(AppDbContext dbContext) : Endpoint<PUT.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid CheckId,
        string? Name,
        RpcCheckSeverity? Severity,
        CheckRequirementRequest[]? Requirements
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            When(
                x => x.Name is not null,
                () => RuleFor(x => x.Name!).ApplyNameValidation());

            When(
                x => x.Severity is not null,
                () => RuleFor(x => x.Severity!.Value)
                    .IsInEnum()
                    .WithMessage("Severity is invalid."));

            When(
                x => x.Requirements is not null,
                () => RuleFor(x => x.Requirements!).SetValidator(new CheckRequirementRequest.Validator()));
        }
    }

    public override void Configure()
    {
        Put("/api/Applications/{ApplicationId}/Checks/{CheckId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var check = await dbContext.RpcChecks
            .Include(check => check.Requirements)
            .SingleOrDefaultAsync(check => check.ApplicationId == req.ApplicationId && check.Id == req.CheckId, ct);

        if(check is null)
        {
            ThrowError("Check not found.", 404);
        }

        if(req.Name is not null)
        {
            check.Name = req.Name;
        }

        if(req.Severity is RpcCheckSeverity severity)
        {
            check.Severity = severity;
        }

        if(req.Requirements is not null)
        {
            if(!await dbContext.AllTagsExistAsync(req.ApplicationId, [.. req.Requirements.Select(static requirement => requirement.TagId)], ct))
            {
                ThrowError("Tag not found.", 404);
            }

            check.Requirements!.RemoveAll(existing => !req.Requirements.Any(requirement => requirement.TagId == existing.TagId));

            foreach(var requirement in req.Requirements)
            {
                var existing = check.Requirements.SingleOrDefault(existing => existing.TagId == requirement.TagId);
                if(existing is null)
                {
                    check.Requirements.Add(new RpcCheckRequirement
                    {
                        CheckId = check.Id,
                        TagId = requirement.TagId,
                        MinCount = requirement.MinCount,
                    });
                }
                else
                {
                    existing.MinCount = requirement.MinCount;
                }
            }
        }

        await dbContext.SaveChangesAsync(ct);
        await Send.NoContentAsync(ct);
    }
}
