namespace Modular.Payments.Gateway;

internal sealed class StripeSettings
{
    public required string SecretKey { get; init; }
    public required string PublishableKey { get; init; }
    public required string WebhookSecret { get; init; }
}
