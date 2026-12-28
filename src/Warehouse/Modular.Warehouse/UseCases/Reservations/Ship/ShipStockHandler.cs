using JasperFx.Events;
using Marten;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Reservations.Models;

namespace Modular.Warehouse.UseCases.Reservations.Ship;

internal sealed class ShipStockHandler : IIntegrationEventConsumer<OrderShippedIntegrationEvent>
{
    private readonly IWarehouseStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ShipStockHandler> _logger;

    public ShipStockHandler(IWarehouseStore store, TimeProvider timeProvider, ILogger<ShipStockHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task ConsumeAsync(OrderShippedIntegrationEvent message, CancellationToken cancellationToken) =>
        StockTransaction.RunAsync(_store, session => ShipAsync(session, message.OrderId, cancellationToken), cancellationToken);

    private async Task ShipAsync(IDocumentSession session, Guid orderId, CancellationToken cancellationToken)
    {
        IEventStream<Reservation> reservation = await session.Events
            .FetchForWriting<Reservation>(Reservation.StreamKey(orderId), cancellationToken);

        if (reservation.Aggregate is { Status: ReservationStatus.Closed })
        {
            _logger.LogInformation("The reservation of order {OrderId} is already closed; ignored.", orderId);
            return;
        }

        if (reservation.Aggregate is not { Status: ReservationStatus.Active })
        {
            throw new InvalidOperationException($"Order {orderId} was shipped, but it has no reserved stock.");
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();

        foreach (ReservedItem item in reservation.Aggregate.Items)
        {
            IEventStream<Product> stream = await session.Events.FetchForWriting<Product>(item.Sku, cancellationToken);
            stream.AppendOne(new ReservedProductShipped(item.Sku, orderId, item.Quantity, now));
        }

        reservation.AppendOne(new ReservationClosed(orderId, now));
        _logger.LogInformation("The stock of order {OrderId} leaves the warehouse.", orderId);
    }
}
