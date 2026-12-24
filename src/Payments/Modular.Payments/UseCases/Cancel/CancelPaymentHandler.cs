using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.Cancel;

internal sealed class CancelPaymentHandler : IIntegrationEventConsumer<OrderCanceledIntegrationEvent>
{
    private readonly PaymentsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CancelPaymentHandler> _logger;

    public CancelPaymentHandler(PaymentsDbContext dbContext, TimeProvider timeProvider, ILogger<CancelPaymentHandler> logger)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ConsumeAsync(OrderCanceledIntegrationEvent message, CancellationToken cancellationToken)
    {
        Payment payment = await PaymentTransaction.RunAsync(_dbContext, async () =>
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            Payment? known = await _dbContext.Payments.FirstOrDefaultAsync(p => p.OrderId == message.OrderId, cancellationToken);
            Payment current = known ?? Payment.Request(message.OrderId, message.CustomerId, message.Total, now);

            if (known is null)
            {
                _dbContext.Payments.Add(current);
            }

            current.CancelOrder(now);
            return current;
        }, cancellationToken);

        _logger.LogInformation("Order {OrderId} was canceled: payment {Status}, refund {RefundStatus}.",
            message.OrderId, payment.Status, payment.RefundStatus);
    }
}
