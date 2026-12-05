using FastEndpoints;

namespace Farsight.Rpc.Api.Endpoints.Health;

public sealed class GET : EndpointWithoutRequest<string>
{
    public override void Configure()
    {
        Get("/api/health");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
        => await Send.OkAsync("Farsight.RPC API is healthy!", ct);
}
