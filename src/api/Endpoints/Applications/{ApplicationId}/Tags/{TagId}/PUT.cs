using Farsight.Common.Extensions;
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
        Guid[]? RuleIds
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
                x => x.RuleIds is not null,
                () => RuleFor(x => x.RuleIds).ApplyDistinctSetValidation("RuleIds"));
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
            .Include(tag => tag.RuleAssignments)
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

        if(req.RuleIds is not null)
        {
            var rules = (await dbContext.RpcRules
                .Where(rule =>
                    rule.ApplicationId == req.ApplicationId &&
                    req.RuleIds.Contains(rule.Id))
                .ToArrayAsync(ct))
                .AsImmutable();

            if(rules.Length != req.RuleIds.Length)
            {
                ThrowError("Rule not found.", 404);
            }

            tag.RuleAssignments!.RemoveAll(ruleAssignment => !rules.Any(rule => rule.Id == ruleAssignment.RuleId));
            tag.RuleAssignments.AddRange(rules
                .Where(rule => !tag.RuleAssignments.Any(ruleAssignment => ruleAssignment.RuleId == rule.Id))
                .Select(rule => RpcRuleAssignment.Create(tag, rule)));
        }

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
