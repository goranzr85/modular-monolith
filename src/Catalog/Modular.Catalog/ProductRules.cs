using FluentValidation;

namespace Modular.Catalog;

internal static class ProductRules
{
    internal const int SkuMaxLength = 15;
    internal const int NameMaxLength = 50;
    private const string SkuPattern = @"\A[A-Z0-9-]{1,15}\z";

    internal static IRuleBuilderOptions<T, string> ValidSku<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty()
        .Matches(SkuPattern)
        .WithMessage("SKU must be 1 to 15 capital letters, digits and hyphens.");

    internal static IRuleBuilderOptions<T, string> ValidName<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty()
        .MaximumLength(NameMaxLength);

    internal static IRuleBuilderOptions<T, decimal> ValidPrice<T>(this IRuleBuilder<T, decimal> rule) => rule
        .GreaterThan(0)
        .Must(price => decimal.Round(price, 2) == price)
        .WithMessage("Price can have at most two decimals.");
}
