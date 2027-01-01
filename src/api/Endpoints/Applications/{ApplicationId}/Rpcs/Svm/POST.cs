using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Api.Validation;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Farsight.Rpc.Api.Endpoints.Applications.Rpcs.Svm;

public sealed class POST(AppDbContext dbContext) : Endpoint<POST.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        Guid EnvironmentId,
        string Chain,
        Uri Address,
        int Order
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.EnvironmentId)
                .NotEmpty()
                .WithMessage("Environment is required.");

            RuleFor(x => x.Chain)
                .ApplySvmChainValidation();

            RuleFor(x => x.Address)
                .ApplyRpcAddressValidation();

            RuleFor(x => x.Order)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Order must be greater than or equal to zero.");
        }
    }

    public override void Configure()
    {
        Post("/api/Applications/{ApplicationId}/Rpcs/Svm");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var environment = await dbContext.ApplicationEnvironments
            .AsNoTracking()
            .Where(environment => environment.ApplicationId == req.ApplicationId && environment.Id == req.EnvironmentId)
            .Select(environment => new
            {
                ChainEnabled = environment.Chains.Contains(req.Chain),
                RpcConflict = dbContext.Rpcs.Any(rpc =>
                    rpc.EnvironmentId == environment.Id &&
                    rpc.Chain == req.Chain &&
                    (rpc.Address == req.Address || rpc.Order == req.Order)),
            })
            .SingleOrDefaultAsync(ct);

        if(environment is null)
        {
            ThrowError("Environment not found.", 404);
        }

        if(!environment.ChainEnabled)
        {
            ThrowError("Chain is not enabled for this environment.");
        }

        if(environment.RpcConflict)
        {
            ThrowError("RPC endpoint or order conflicts with an existing RPC for this chain and environment.", 409);
        }

        dbContext.Rpcs.Add(new RpcEndpoint
        {
            Id = Guid.NewGuid(),
            ApplicationId = req.ApplicationId,
            EnvironmentId = req.EnvironmentId,
            Chain = req.Chain,
            Address = req.Address,
            Capabilities = [],
            EthGetLogsLimit = null,
            Order = req.Order,
        });

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            await dbContext.SaveChangesAsync(ct);
            await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
            await transaction.CommitAsync(ct);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            ThrowError("RPC endpoint or order conflicts with an existing RPC for this chain and environment.", 409);
        }

        await Send.NoContentAsync(ct);
    }
}
