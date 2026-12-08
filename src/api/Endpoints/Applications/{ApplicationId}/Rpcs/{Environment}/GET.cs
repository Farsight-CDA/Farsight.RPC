using Farsight.Common.Extensions;
using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Persistence.Entities.Rpc;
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

    public new sealed record Response(
        RpcEndpoint[] Rpcs,
        PublicRpc[] PublicRpcs,
        PublicRpcsStatus PublicRpcsStatus,
        Dictionary<Guid, Guid> ProviderIdByRpcId,
        Dictionary<Guid, Guid[]> TagIdsByRpcId,
        Dictionary<Guid, Guid[]> InvalidTagIdsByRpcId,
        Dictionary<Guid, ProbeSummary> LastProbeByRpcId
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
            .ToArrayAsync(ct);

        var providerMatcher = new RpcProviderMatcher(providers);
        var providerIdByRpcId = rpcs
            .Select(rpc => (rpc.Id, Provider: providerMatcher.Resolve(rpc.Address)))
            .Where(static entry => entry.Provider is not null)
            .ToDictionary(static entry => entry.Id, static entry => entry.Provider!.Id);

        var tags = (await dbContext.RpcTags
            .AsNoTracking()
            .IncludeResolutionData()
            .Where(tag => tag.ApplicationId == req.ApplicationId)
            .ToArrayAsync(ct))
            .AsImmutable();

        var tagsByRpcId = RpcTagResolution.ResolveTagsByRpcId(tags, rpcs.AsImmutable());
        var invalidTagsByRpcId = RpcTagResolution.ResolveInvalidManualTagsByRpcId(tags, rpcs.AsImmutable());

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

        var tagIdsByRpcId = tagsByRpcId.ToDictionary(
            static rpcTags => rpcTags.Key,
            static rpcTags => rpcTags.Select(static tag => tag.Id).Order().ToArray());
        var invalidTagIdsByRpcId = invalidTagsByRpcId.ToDictionary(
            static rpcTags => rpcTags.Key,
            static rpcTags => rpcTags.Select(static tag => tag.Id).Order().ToArray());

        var lastProbeByRpcId = rpcs
            .Where(static rpc => rpc.LastProbe is not null)
            .ToDictionary(
                static rpc => rpc.Id,
                static rpc => new ProbeSummary(rpc.LastProbe!.ProbedAt, rpc.LastProbe.Capabilities, rpc.LastProbe.EthGetLogsLimit));

        await Send.OkAsync(new Response(rpcs, publicRpcs, publicRpcsState.Status, providerIdByRpcId, tagIdsByRpcId, invalidTagIdsByRpcId, lastProbeByRpcId), ct);
    }
}
