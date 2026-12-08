using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.RpcProviders;

public sealed class GET(AppDbContext dbContext) : EndpointWithoutRequest<GET.RpcProviderSummary[]>
{
    public sealed record RpcProviderSummary(
        Guid Id,
        string Name,
        int RateLimit,
        string AddressPattern,
        int Order,
        int RpcCount
    );

    public override void Configure()
    {
        Get("/api/RpcProviders");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var providers = await dbContext.RpcProviders
            .AsNoTracking()
            .OrderBy(static provider => provider.Order)
            .ThenBy(static provider => provider.Id)
            .ToArrayAsync(ct);

        var rpcAddresses = await dbContext.Rpcs
            .AsNoTracking()
            .Select(static rpc => rpc.Address)
            .ToArrayAsync(ct);

        var matcher = new RpcProviderMatcher(providers);
        var rpcCounts = new Dictionary<Guid, int>();

        foreach(var address in rpcAddresses)
        {
            if(matcher.Resolve(address) is { } matched)
            {
                rpcCounts[matched.Id] = rpcCounts.GetValueOrDefault(matched.Id) + 1;
            }
        }

        var summaries = providers
            .Select(provider => new RpcProviderSummary(
                provider.Id,
                provider.Name,
                provider.RateLimit,
                provider.AddressPattern,
                provider.Order,
                rpcCounts.GetValueOrDefault(provider.Id)
            ))
            .ToArray();

        await Send.OkAsync(summaries, ct);
    }
}
