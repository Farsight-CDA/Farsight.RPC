using Farsight.Rpc.Types;
using FluentValidation;

namespace Farsight.Rpc.Api.Endpoints.Applications.Tags;

public sealed record TagConditionRequest(
    RpcTagConditionMode Mode,
    RpcCapability[] Capabilities
)
{
    public sealed class Validator : AbstractValidator<TagConditionRequest[]>
    {
        public Validator()
        {
            RuleForEach(x => x)
                .ChildRules(condition =>
                {
                    condition.RuleFor(x => x.Mode)
                        .IsInEnum()
                        .WithMessage("Condition mode is invalid.");

                    condition.RuleFor(x => x.Capabilities)
                        .Cascade(CascadeMode.Stop)
                        .NotEmpty()
                        .WithMessage("Every condition needs at least one capability.")
                        .Must(static capabilities => capabilities.Distinct().Count() == capabilities.Length)
                        .WithMessage("Condition capabilities must not contain duplicates.");

                    condition.RuleForEach(x => x.Capabilities)
                        .IsInEnum()
                        .WithMessage("Condition capability is invalid.");
                });
        }
    }
}
