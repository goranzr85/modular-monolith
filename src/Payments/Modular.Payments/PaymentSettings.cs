using Microsoft.Extensions.Configuration;
using Modular.Payments.Gateway;

namespace Modular.Payments;

public static class PaymentSettings
{
    private const string GatewayKey = "Payments:Gateway";
    private const string Fake = "Fake";
    private const string Stripe = "Stripe";

    public static void Validate(IConfiguration configuration, bool isProduction)
    {
        string gateway = GatewayOf(configuration);

        if (gateway == Stripe)
        {
            StripeSettingsOf(configuration);
            return;
        }

        if (gateway != Fake)
        {
            throw new InvalidOperationException($"{GatewayKey} is '{gateway}', but only '{Fake}' and '{Stripe}' are supported.");
        }

        if (isProduction)
        {
            throw new InvalidOperationException($"{GatewayKey} '{Fake}' is not allowed in Production.");
        }
    }

    public static bool UsesFakeGateway(IConfiguration configuration) => GatewayOf(configuration) == Fake;

    internal static StripeSettings StripeSettingsOf(IConfiguration configuration) => new()
    {
        SecretKey = Required(configuration, "Stripe:SecretKey"),
        PublishableKey = Required(configuration, "Stripe:PublishableKey"),
        WebhookSecret = Required(configuration, "Stripe:WebhookSecret")
    };

    private static string GatewayOf(IConfiguration configuration) => configuration[GatewayKey] ?? Fake;

    private static string Required(IConfiguration configuration, string key) => configuration[key] is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"{GatewayKey} is '{Stripe}', but {key} is missing. Without it only '{Fake}' is supported.");
}
