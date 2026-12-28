using Microsoft.Extensions.Configuration;
using Xunit;

namespace Modular.Payments.IntegrationTests;

public sealed class PaymentSettingsTests
{
    [Fact]
    public void Stripe_IsAllowedInProduction_WithAllItsKeys()
    {
        IConfiguration configuration = Configuration("Stripe");

        PaymentSettings.Validate(configuration, isProduction: true);

        Assert.False(PaymentSettings.UsesFakeGateway(configuration));
    }

    [Theory]
    [InlineData("Stripe:SecretKey")]
    [InlineData("Stripe:PublishableKey")]
    [InlineData("Stripe:WebhookSecret")]
    public void Stripe_NeedsEveryKey(string missing)
    {
        IConfiguration configuration = Configuration("Stripe");
        configuration[missing] = "";

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            PaymentSettings.Validate(configuration, isProduction: false));

        Assert.Contains($"{missing} is missing", error.Message);
    }

    [Fact]
    public void AnUnknownGateway_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => PaymentSettings.Validate(Configuration("Paypal"), isProduction: false));
    }

    private static IConfiguration Configuration(string gateway) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Payments:Gateway"] = gateway,
            ["Stripe:SecretKey"] = "sk_test_none",
            ["Stripe:PublishableKey"] = "pk_test_none",
            ["Stripe:WebhookSecret"] = "whsec_none"
        })
        .Build();
}
