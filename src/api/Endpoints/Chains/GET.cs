using Farsight.Chains;
using Farsight.Rpc.Api.Auth;
using FastEndpoints;

namespace Farsight.Rpc.Api.Endpoints.Chains;

public sealed class GET : EndpointWithoutRequest<GET.Response>
{
    public new sealed record Response(string[] Evm, string[] Svm);

    public override void Configure()
    {
        Get("/api/Chains");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(CancellationToken ct)
        => await Send.OkAsync(new Response(
            [.. EvmChainRegistry.Chains.Select(x => x.Name)],
            [.. SvmChainRegistry.Chains.Select(x => x.Name)]
        ), ct);
}
