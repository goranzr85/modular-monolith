using ErrorOr;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Warehouse.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.StockRejected;

internal sealed class StockReservationRejectedHandler : IIntegrationEventConsumer<StockReservationRejectedIntegrationEvent>
{
    private readonly IOrderStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StockReservationRejectedHandler> _logger;

    public StockReservationRejectedHandler(IOrderStore store, TimeProvider timeProvider, ILogger<StockReservationRejectedHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ConsumeAsync(StockReservationRejectedIntegrationEvent message, CancellationToken cancellationToken)
    {
        ErrorOr<OrderCanceled> result = await OrderTransaction.RunAsync(_store, message.OrderId,
            order => order.Cancel(CancellationReason.OutOfStock, message.MissingSkus, _timeProvider.GetUtcNow()), cancellationToken);

        if (result.IsError && result.FirstError.Type is ErrorType.NotFound)
        {
            throw new InvalidOperationException(result.FirstError.Description);
        }

        if (result.IsError)
        {
            _logger.LogInformation("The answer about the stock of order {OrderId} is outdated; ignored. {Reason}",
                message.OrderId, result.FirstError.Description);
        }
    }
}
