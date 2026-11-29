using FluentValidation;

namespace Farsight.Rpc.Api.Endpoints.Applications.Checks;

public sealed record CheckRequirementRequest(
    Guid TagId,
    int MinCount
)
{
    public sealed class Validator : AbstractValidator<CheckRequirementRequest[]>
    {
        public Validator()
        {
            RuleFor(x => x)
                .NotEmpty()
                .WithMessage("At least one requirement is required.")
                .Must(static requirements => requirements.DistinctBy(static requirement => requirement.TagId).Count() == requirements.Length)
                .WithMessage("Requirements must not reference a tag more than once.");

            RuleForEach(x => x)
                .Must(static requirement => requirement.MinCount > 0)
                .WithMessage("Requirement minimum count must be greater than zero.");
        }
    }
}
