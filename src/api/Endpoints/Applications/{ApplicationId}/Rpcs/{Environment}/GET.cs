using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Rpcs;

public sealed class GET(AppDbContext dbContext, PublicRpcRegistry publicRpcRegistry) : Endpoint<GET.Request, GET.Response>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid EnvironmentId
    );

    public sealed record PublicRpc(string Chain, Uri Address);

    public sealed record ProbeSummary(DateTimeOffset ProbedAt, RpcCapability[] Capabilities, ulong? EthGetLogsLimit);

    public sealed record RpcSummary(
        Guid Id,
        Guid ApplicationId,
        Guid EnvironmentId,
        string Chain,
        Uri Address,
        Guid? ProviderId,
        RpcCapability[] Capabilities,
        ulong? EthGetLogsLimit,
        int Order,
        Guid[] TagIds,
        Guid[] InvalidTagIds,
        ProbeSummary? LastProbe
    );

    public new sealed record Response(
        RpcSummary[] Rpcs,
        PublicRpc[] PublicRpcs,
        PublicRpcsStatus PublicRpcsStatus
    );

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.EnvironmentId)
                .Must(static environmentId => environmentId != Guid.Empty)
                .WithMessage("Environment is required.");
        }
    }

    public override void Configure()
    {
        Get("/api/Applications/{ApplicationId}/Rpcs/{EnvironmentId}");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        if(!await dbContext.ConsumerApplications.AnyAsync(a => a.Id == req.ApplicationId, ct))
        {
            ThrowError("Application not found.", 404);
        }

        if(!await dbContext.ApplicationEnvironments.AnyAsync(environment => environment.ApplicationId == req.ApplicationId && environment.Id == req.EnvironmentId, ct))
        {
            ThrowError("Environment not found.", 404);
        }

        var rpcs = await dbContext.Rpcs
            .AsNoTracking()
            .Include(rpc => rpc.LastProbe)
            .Where(rpc => rpc.ApplicationId == req.ApplicationId && rpc.EnvironmentId == req.EnvironmentId)
            .OrderBy(rpc => rpc.Chain)
            .ThenBy(rpc => rpc.Order)
            .ThenBy(rpc => rpc.Id)
            .ToArrayAsync(ct);

        var providers = await dbContext.RpcProviders
            .AsNoTracking()
            .Where(provider => provider.ApplicationId == req.ApplicationId)
            .ToArrayAsync(ct);

        var tags = await dbContext.RpcTags
            .AsNoTracking()
            .IncludeResolutionData()
            .Where(tag => tag.ApplicationId == req.ApplicationId)
            .ToArrayAsync(ct);

        var resolvedRpcs = RpcResolution.Resolve(rpcs, providers, tags);

        var publicRpcSettings = await dbContext.ApplicationEnvironments
            .AsNoTracking()
            .Where(environment => environment.ApplicationId == req.ApplicationId && environment.Id == req.EnvironmentId)
            .Select(environment => new { environment.Chains, environment.EnablePublicRpcs })
            .SingleAsync(ct);

        var publicRpcsState = publicRpcSettings.EnablePublicRpcs
            ? publicRpcRegistry.State
            : PublicRpcRegistryState.Disabled.Instance;

        var publicRpcs = publicRpcsState is PublicRpcRegistryState.Ready readyPublicRpcs
            ? publicRpcSettings.Chains
                .SelectMany(chain => readyPublicRpcs.GetRpcs(chain).Select(address => new PublicRpc(chain, address)))
                .ToArray()
            : [];

        var summaries = resolvedRpcs
            .Select(static item => new RpcSummary(
                item.Rpc.Id,
                item.Rpc.ApplicationId,
                item.Rpc.EnvironmentId,
                item.Rpc.Chain,
                item.Rpc.Address,
                item.Provider.Id == RpcProviderMatcher.PublicFallback.Id ? null : item.Provider.Id,
                item.Rpc.Capabilities,
                item.Rpc.EthGetLogsLimit,
                item.Rpc.Order,
                [.. item.Tags.Select(static tag => tag.Id).Order()],
                [.. item.InvalidManualTags.Select(static tag => tag.Id).Order()],
                item.Rpc.LastProbe is { } probe
                    ? new ProbeSummary(probe.ProbedAt, probe.Capabilities, probe.EthGetLogsLimit)
                    : null
            ))
            .ToArray();

        await Send.OkAsync(new Response(summaries, publicRpcs, publicRpcsState.Status), ct);
    }
}
