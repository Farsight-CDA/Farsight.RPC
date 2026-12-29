using Farsight.Chains;
using FluentValidation;
using System.Text.RegularExpressions;

namespace Farsight.Rpc.Api.Common.Extensions;

public static partial class ValidationExtensions
{
    public const int MAX_DESCRIPTION_LENGTH = 500;
    public const int MAX_ADDRESS_PATTERN_LENGTH = 500;

    extension<T>(IRuleBuilder<T, string> ruleBuilder)
    {
        public IRuleBuilderOptions<T, string> ApplyChainValidation()
            => ruleBuilder
                .Must(static chain => EvmChainRegistry.Chains.Any(x => x.Name == chain) || SvmChainRegistry.Chains.Any(x => x.Name == chain))
                .WithMessage("Chain is invalid.");

        public IRuleBuilderOptions<T, string> ApplyEvmChainValidation()
            => ruleBuilder
                .Must(static chain => EvmChainRegistry.Chains.Any(x => x.Name == chain))
                .WithMessage("Chain is not a valid EVM chain.");

        public IRuleBuilderOptions<T, string> ApplySvmChainValidation()
            => ruleBuilder
                .Must(static chain => SvmChainRegistry.Chains.Any(x => x.Name == chain))
                .WithMessage("Chain is not a valid SVM chain.");
    }

    extension<T>(IRuleBuilderInitial<T, string?> ruleBuilder)
    {
        public IRuleBuilderOptions<T, string?> ApplyDescriptionValidation()
            => ruleBuilder
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage("Description is required.")
                .MaximumLength(MAX_DESCRIPTION_LENGTH)
                .WithMessage($"Description must not exceed {MAX_DESCRIPTION_LENGTH} characters.");

        public IRuleBuilderOptions<T, string?> ApplyNameValidation()
            => ruleBuilder
                .Cascade(CascadeMode.Stop)
                .Must(static name => !String.IsNullOrWhiteSpace(name))
                .WithMessage("Name is required.")
                .Must(static name => name is not null && name.AsSpan().Trim().Length == name.Length)
                .WithMessage("Name cannot have leading or trailing whitespace.")
                .Must(static name => name is not null && AllowedNameCharactersRegex().IsMatch(name))
                .WithMessage("Name can only contain letters, numbers, spaces, periods, underscores, hyphens, and number signs (#).");

        public IRuleBuilderOptions<T, string?> ApplyColorValidation()
            => ruleBuilder
                .Cascade(CascadeMode.Stop)
                .Must(static color => !String.IsNullOrEmpty(color))
                .WithMessage("Color is required.")
                .Must(static color => color is not null && ColorRegex().IsMatch(color))
                .WithMessage("Color must be a valid hex color code (e.g. #FF5722).");

        public IRuleBuilderOptionsConditions<T, string?> ApplyAddressPatternValidation()
            => ruleBuilder
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithMessage("URL regex pattern is required.")
                .MaximumLength(MAX_ADDRESS_PATTERN_LENGTH)
                .WithMessage($"URL regex pattern must not exceed {MAX_ADDRESS_PATTERN_LENGTH} characters.")
                .Custom(static (pattern, context) =>
                {
                    try
                    {
                        _ = new Regex(pattern!);
                    }
                    catch(ArgumentException ex)
                    {
                        context.AddFailure($"URL regex pattern is invalid: {ex.Message}");
                    }
                });
    }

    extension<T, TItem>(IRuleBuilderInitial<T, TItem[]?> ruleBuilder)
    {
        public IRuleBuilderOptions<T, TItem[]?> ApplyDistinctSetValidation(string propertyName)
            => ruleBuilder
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage($"{propertyName} is required.")
                .Must(static values => values!.Distinct().Count() == values!.Length)
                .WithMessage($"{propertyName} must not contain duplicates.");
    }

    [GeneratedRegex("^[A-Za-z0-9_. #-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedNameCharactersRegex();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorRegex();
}
