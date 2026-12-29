using Farsight.Chains;
using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Persistence;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Types;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace Farsight.Rpc.Api.Endpoints.Applications.Rpcs.Probe;

public sealed class POST(RpcChainProbe chainProbe, AppDbContext dbContext) : Endpoint<POST.Request, POST.Response>
{
    public sealed record Request(
        [property: RouteParam] Guid ApplicationId,
        [property: RouteParam] Guid RpcId
    );

    public new sealed record Response(DateTimeOffset ProbedAt, RpcProbeResult Result);

    public override void Configure()
    {
        Post("/api/Applications/{ApplicationId}/Rpcs/{RpcId}/Probe");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        var rpc = await dbContext.Rpcs
            .Include(rpc => rpc.LastProbe)
            .SingleOrDefaultAsync(rpc => rpc.ApplicationId == req.ApplicationId && rpc.Id == req.RpcId, ct);

        if(rpc is null)
        {
            ThrowError("RPC not found.", 404);
        }

        if(!EvmChainRegistry.IsRegisteredChain(rpc.Chain))
        {
            ThrowError("Probing is only supported for EVM chains.");
        }

        switch(await chainProbe.ProbeAsync(rpc.Address, rpc.Chain, ct))
        {
            case RpcChainProbeOutcome.Failure failure:
                ThrowError(failure.Message, failure.StatusCode);
                break;
            case RpcProbeResult result:
                rpc.RecordProbe(result.Capabilities, result.EthGetLogsLimit);
                await dbContext.SaveChangesAsync(ct);
                await Send.OkAsync(new Response(rpc.LastProbe!.ProbedAt, result), ct);
                break;
        }
    }
}
