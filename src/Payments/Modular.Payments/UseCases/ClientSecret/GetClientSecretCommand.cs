using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Payments.Errors;
using Modular.Payments.Gateway;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.ClientSecret;

internal sealed record GetClientSecretCommand(Guid OrderId, Guid CustomerId);

internal sealed class GetClientSecretCommandHandler
{
    private readonly PaymentsDbContext _dbContext;
    private readonly IPaymentGateway _gateway;
    private readonly TimeProvider _timeProvider;

    public GetClientSecretCommandHandler(PaymentsDbContext dbContext, IPaymentGateway gateway, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _gateway = gateway;
        _timeProvider = timeProvider;
    }

    public Task<ErrorOr<string>> Handle(GetClientSecretCommand command, CancellationToken cancellationToken)
    {
        GatewayPayment? created = null;

        return PaymentTransaction.RunAsync<ErrorOr<string>>(_dbContext, async () =>
        {
            Payment? payment = await _dbContext.Payments
                .FirstOrDefaultAsync(p => p.OrderId == command.OrderId && p.CustomerId == command.CustomerId, cancellationToken);

            if (payment is null)
            {
                return PaymentErrors.NotFound(command.OrderId);
            }

            if (payment.Status is PaymentStatus.AwaitingPayment)
            {
                created ??= await _gateway.CreatePaymentAsync(payment.OrderId, payment.Amount, cancellationToken);
            }

            if (created is not null)
            {
                payment.StartAtGateway(created.Id, _timeProvider.GetUtcNow());
            }

            if (payment.Status is not PaymentStatus.AwaitingPayment)
            {
                return PaymentErrors.NotAwaited(payment.Status);
            }

            return payment.GatewayPaymentId == created!.Id ? created.ClientSecret : PaymentErrors.NotContinued();
        }, cancellationToken);
    }
}
