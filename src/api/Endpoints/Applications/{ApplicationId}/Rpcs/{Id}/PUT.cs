using Farsight.Chains;
using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Rpcs;

public sealed class PUT(AppDbContext dbContext) : Endpoint<PUT.Request>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid RpcId,
        RpcCapability[]? Capabilities,
        ulong? EthGetLogsLimit
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            When(
                x => x.Capabilities is not null,
                () =>
                {
                    RuleFor(x => x.Capabilities!)
                        .Must(static capabilities => capabilities.Distinct().Count() == capabilities.Length)
                        .WithMessage("Capabilities must not contain duplicates.");

                    RuleForEach(x => x.Capabilities!)
                        .IsInEnum()
                        .WithMessage("Capability is invalid.");
                });

            When(
                x => x.EthGetLogsLimit is not null,
                () => RuleFor(x => x.EthGetLogsLimit)
                    .GreaterThan(0UL)
                    .WithMessage("eth_getLogs limit must be greater than zero."));

            RuleFor(x => x)
                .Must(x => x.Capabilities is null
                    || x.Capabilities.Contains(RpcCapability.GetLogs)
                    || x.EthGetLogsLimit is null)
                .WithMessage("eth_getLogs limit must be null without the GetLogs capability.");
        }
    }

    public override void Configure()
    {
        Put("/api/Applications/{ApplicationId}/Rpcs/{RpcId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var rpc = await dbContext.Rpcs
            .SingleOrDefaultAsync(rpc => rpc.ApplicationId == req.ApplicationId && rpc.Id == req.RpcId, ct);

        if(rpc is null)
        {
            ThrowError("RPC not found.", 404);
        }

        if(!EvmChainRegistry.IsRegisteredChain(rpc.Chain))
        {
            ThrowError("Capabilities are only supported for EVM chains.");
        }

        if(req.Capabilities is { } capabilities)
        {
            rpc.Capabilities = capabilities;
            if(!capabilities.Contains(RpcCapability.GetLogs))
            {
                rpc.EthGetLogsLimit = null;
            }
        }

        if(req.EthGetLogsLimit is ulong ethGetLogsLimit)
        {
            rpc.EthGetLogsLimit = ethGetLogsLimit;
        }

        bool hasGetLogs = rpc.Capabilities.Contains(RpcCapability.GetLogs);
        if(hasGetLogs && rpc.EthGetLogsLimit is null)
        {
            ThrowError("GetLogs capability requires a positive eth_getLogs limit.", 400);
        }

        if(!hasGetLogs && rpc.EthGetLogsLimit is not null)
        {
            ThrowError("eth_getLogs limit must be null without the GetLogs capability.", 400);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        if(await dbContext.SaveChangesAsync(ct) > 0)
        {
            await dbContext.IncrementRpcConfigurationVersionAsync(req.ApplicationId, ct);
        }

        await transaction.CommitAsync(ct);

        await Send.NoContentAsync(ct);
    }
}
