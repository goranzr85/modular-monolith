using Modular.Common;

namespace Modular.Payments.IntegrationTests;

// Test-only gateway that accepts every charge, so the tests never call Stripe.
internal sealed class SucceedingPaymentGatewayClient : IPaymentGatewayClient
{
    public Task<PaymentChargeResult> ChargeAsync(Guid orderId, Price amount, CancellationToken cancellationToken) =>
        Task.FromResult(PaymentChargeResult.Success($"test_{orderId}"));
}
