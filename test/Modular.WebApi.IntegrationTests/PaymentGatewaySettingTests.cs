using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class PaymentGatewaySettingTests
{
    [Theory]
    [InlineData("Production", null, "not allowed in Production")]
    [InlineData("Production", "Fake", "not allowed in Production")]
    [InlineData("Testing", "Stripe", "only 'Fake' is supported")]
    public void TheHost_DoesNotStartWithAGatewayItCannotUse(string environment, string? gateway, string expected)
    {
        using WebApplicationFactory<Program> host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);

            if (gateway is not null)
            {
                builder.UseSetting("Payments:Gateway", gateway);
            }
        });

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => host.Services);

        Assert.Contains(expected, error.Message);
    }
}
