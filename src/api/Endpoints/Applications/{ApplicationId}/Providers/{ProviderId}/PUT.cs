using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Farsight.Rpc.Api.Endpoints.Applications.Providers;

public sealed class PUT(AppDbContext dbContext) : Endpoint<PUT.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid ProviderId,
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
        Put("/api/Applications/{ApplicationId}/Providers/{ProviderId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var rpcProvider = await dbContext.RpcProviders
            .SingleOrDefaultAsync(provider =>
                provider.ApplicationId == req.ApplicationId &&
                provider.Id == req.ProviderId, ct);

        if(rpcProvider is null)
        {
            ThrowError("RPC provider not found.", 404);
        }

        if(await dbContext.RpcProviders.AnyAsync(provider =>
            provider.ApplicationId == req.ApplicationId &&
            provider.Id != req.ProviderId &&
            provider.Name == req.Name, ct))
        {
            ThrowError("An RPC provider with this name already exists.", 409);
        }

        rpcProvider.Name = req.Name;
        rpcProvider.RateLimit = req.RateLimit;
        rpcProvider.IsFree = req.IsFree;
        rpcProvider.AddressPattern = req.AddressPattern;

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
            ThrowError("An RPC provider with this name already exists.", 409);
        }

        await Send.NoContentAsync(ct);
    }
}
