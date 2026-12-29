using Farsight.Rpc.Api.Auth;
using Farsight.Rpc.Api.Common.Extensions;
using Farsight.Rpc.Api.Services;
using Farsight.Rpc.Api.Validation;
using Farsight.Rpc.Types;
using FastEndpoints;
using FluentValidation;

namespace Farsight.Rpc.Api.Endpoints.Rpcs.Validate;

public sealed class POST(RpcChainProbe chainProbe) : Endpoint<POST.Request, RpcProbeResult>
{
    public sealed record Request(Uri Address, string Chain);

    public sealed class Validator : Validator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Address)
                .ApplyRpcAddressValidation();

            RuleFor(x => x.Chain)
                .ApplyEvmChainValidation();
        }
    }

    public override void Configure()
    {
        Post("/api/Rpcs/Validate");
        Roles(AuthRoles.ADMIN);
    }

    public override async Task HandleAsync(Request req, CancellationToken ct)
    {
        switch(await chainProbe.ProbeAsync(req.Address, req.Chain, ct))
        {
            case RpcChainProbeOutcome.Failure failure:
                ThrowError(failure.Message, failure.StatusCode);
                break;
            case RpcProbeResult result:
                await Send.OkAsync(result, ct);
                break;
        }
    }
}
