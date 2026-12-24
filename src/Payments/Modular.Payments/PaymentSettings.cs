using Microsoft.Extensions.Configuration;

namespace Modular.Payments;

public static class PaymentSettings
{
    private const string GatewayKey = "Payments:Gateway";
    private const string Fake = "Fake";

    public static void Validate(IConfiguration configuration, bool isProduction)
    {
        string gateway = configuration[GatewayKey] ?? Fake;

        if (gateway != Fake)
        {
            throw new InvalidOperationException($"{GatewayKey} is '{gateway}', but only '{Fake}' is supported.");
        }

        if (isProduction)
        {
            throw new InvalidOperationException($"{GatewayKey} '{Fake}' is not allowed in Production.");
        }
    }
}
