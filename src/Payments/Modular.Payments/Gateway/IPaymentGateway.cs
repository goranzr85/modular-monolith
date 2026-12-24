namespace Modular.Payments.Gateway;

internal sealed record GatewayPayment(string Id, string ClientSecret);

internal enum CancellationAnswer
{
    Canceled,
    AlreadyPaid
}

internal interface IPaymentGateway
{
    Task<GatewayPayment> CreatePaymentAsync(Guid orderId, decimal amount, CancellationToken cancellationToken);

    Task<CancellationAnswer> CancelPaymentAsync(string gatewayPaymentId, CancellationToken cancellationToken);

    Task<string> RefundAsync(Guid orderId, string gatewayPaymentId, CancellationToken cancellationToken);
}
