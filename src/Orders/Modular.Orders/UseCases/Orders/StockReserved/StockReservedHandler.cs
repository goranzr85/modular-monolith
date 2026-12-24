using ErrorOr;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Warehouse.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.StockReserved;

internal sealed class StockReservedHandler : IIntegrationEventConsumer<StockReservedIntegrationEvent>
{
    private readonly IOrderStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StockReservedHandler> _logger;

    public StockReservedHandler(IOrderStore store, TimeProvider timeProvider, ILogger<StockReservedHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ConsumeAsync(StockReservedIntegrationEvent message, CancellationToken cancellationToken)
    {
        ErrorOr<OrderStockReserved> result = await OrderTransaction.RunAsync(_store, message.OrderId,
            order => order.ReserveStock(_timeProvider.GetUtcNow()), cancellationToken);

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
