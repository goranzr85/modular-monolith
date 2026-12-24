using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.Request;

internal sealed class RequestPaymentHandler : IIntegrationEventConsumer<RequestPayment>
{
    private readonly PaymentsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RequestPaymentHandler> _logger;

    public RequestPaymentHandler(PaymentsDbContext dbContext, TimeProvider timeProvider, ILogger<RequestPaymentHandler> logger)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ConsumeAsync(RequestPayment message, CancellationToken cancellationToken)
    {
        bool isNew = await PaymentTransaction.RunAsync(_dbContext, async () =>
        {
            if (await _dbContext.Payments.AnyAsync(p => p.OrderId == message.OrderId, cancellationToken))
            {
                return false;
            }

            _dbContext.Payments.Add(Payment.Request(message.OrderId, message.CustomerId, message.Amount, _timeProvider.GetUtcNow()));
            return true;
        }, cancellationToken);

        if (isNew)
        {
            _logger.LogInformation("Order {OrderId} can be paid.", message.OrderId);
        }
        else
        {
            _logger.LogInformation("The payment of order {OrderId} is already known; ignored.", message.OrderId);
        }
    }
}
