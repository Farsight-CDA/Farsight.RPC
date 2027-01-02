using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities;
using Farsight.Rpc.Api.Services;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Farsight.Rpc.Api.Endpoints.Applications.Providers;

public sealed class POST(AppDbContext dbContext) : Endpoint<POST.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        string Name,
        int RateLimit,
        bool IsFree,
        string AddressPattern
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Name)
                .ApplyNameValidation()
                .Must(static name => !String.Equals(name, RpcProviderMatcher.PublicFallback.Name, StringComparison.OrdinalIgnoreCase))
                .WithMessage($"'{RpcProviderMatcher.PublicFallback.Name}' is reserved for the built-in fallback provider.");

            RuleFor(x => x.RateLimit)
                .Cascade(CascadeMode.Stop)
                .GreaterThan(0)
                .WithMessage("Rate limit must be greater than 0.");

            RuleFor(x => x.AddressPattern).ApplyAddressPatternValidation();
        }
    }

    public override void Configure()
    {
        Post("/api/Applications/{ApplicationId}/Providers");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        if(!await dbContext.ConsumerApplications.AnyAsync(application => application.Id == req.ApplicationId, ct))
        {
            ThrowError("Application not found.", 404);
        }

        if(await dbContext.RpcProviders.AnyAsync(provider => provider.ApplicationId == req.ApplicationId && provider.Name == req.Name, ct))
        {
            ThrowError("An RPC provider with this name already exists.", 409);
        }

        int nextOrder = (await dbContext.RpcProviders
            .Where(provider => provider.ApplicationId == req.ApplicationId)
            .MaxAsync(static provider => (int?) provider.Order, ct) ?? -1) + 1;

        var rpcProvider = new RpcProvider
        {
            Id = Guid.NewGuid(),
            ApplicationId = req.ApplicationId,
            Name = req.Name,
            RateLimit = req.RateLimit,
            IsFree = req.IsFree,
            AddressPattern = req.AddressPattern,
            Order = nextOrder,
        };

        dbContext.RpcProviders.Add(rpcProvider);

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            await dbContext.SaveChangesAsync(ct);
            await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
            await transaction.CommitAsync(ct);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ThrowError("An RPC provider with this name or priority already exists.", 409);
        }

        await Send.NoContentAsync(ct);
    }
}
