namespace Modular.Payments.Gateway;

internal sealed class FakePaymentGateway : IPaymentGateway
{
    public Task<GatewayPayment> CreatePaymentAsync(Guid orderId, decimal amount, CancellationToken cancellationToken) =>
        Task.FromResult(new GatewayPayment($"fake_{orderId:N}", $"fake_{orderId:N}_secret"));

    public Task<CancellationAnswer> CancelPaymentAsync(string gatewayPaymentId, CancellationToken cancellationToken) =>
        Task.FromResult(CancellationAnswer.Canceled);

    public Task<string> RefundAsync(Guid orderId, string gatewayPaymentId, CancellationToken cancellationToken) =>
        Task.FromResult($"fake_refund_{orderId:N}");
}
