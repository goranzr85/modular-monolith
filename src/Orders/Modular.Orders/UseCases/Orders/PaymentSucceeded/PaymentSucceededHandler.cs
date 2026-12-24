using ErrorOr;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Payments.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.PaymentSucceeded;

internal sealed class PaymentSucceededHandler : IIntegrationEventConsumer<PaymentSucceededIntegrationEvent>
{
    private readonly IOrderStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PaymentSucceededHandler> _logger;

    public PaymentSucceededHandler(IOrderStore store, TimeProvider timeProvider, ILogger<PaymentSucceededHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ConsumeAsync(PaymentSucceededIntegrationEvent message, CancellationToken cancellationToken)
    {
        ErrorOr<OrderPaid> result = await OrderTransaction.RunAsync(_store, message.OrderId,
            order => order.Pay(message.PaymentId, _timeProvider.GetUtcNow()), cancellationToken);

        if (result.IsError && result.FirstError.Type is ErrorType.NotFound)
        {
            throw new InvalidOperationException(result.FirstError.Description);
        }

        if (result.IsError)
        {
            _logger.LogInformation("The payment of order {OrderId} is repeated or too late; ignored. {Reason}",
                message.OrderId, result.FirstError.Description);
        }
    }
}
