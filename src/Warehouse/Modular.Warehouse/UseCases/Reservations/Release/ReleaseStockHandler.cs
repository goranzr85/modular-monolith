using JasperFx.Events;
using Marten;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Reservations.Models;

namespace Modular.Warehouse.UseCases.Reservations.Release;

internal sealed class ReleaseStockHandler : IIntegrationEventConsumer<OrderCanceledIntegrationEvent>
{
    private readonly IWarehouseStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReleaseStockHandler> _logger;

    public ReleaseStockHandler(IWarehouseStore store, TimeProvider timeProvider, ILogger<ReleaseStockHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task ConsumeAsync(OrderCanceledIntegrationEvent message, CancellationToken cancellationToken) =>
        StockTransaction.RunAsync(_store, session => ReleaseAsync(session, message.OrderId, cancellationToken), cancellationToken);

    private async Task ReleaseAsync(IDocumentSession session, Guid orderId, CancellationToken cancellationToken)
    {
        IEventStream<Reservation> reservation = await session.Events
            .FetchForWriting<Reservation>(Reservation.StreamKey(orderId), cancellationToken);

        if (reservation.Aggregate is { Status: not ReservationStatus.Active })
        {
            _logger.LogInformation("The reservation of order {OrderId} is already {Status}; ignored.",
                orderId, reservation.Aggregate.Status);
            return;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();

        foreach (string sku in (reservation.Aggregate?.Items ?? []).Select(item => item.Sku))
        {
            IEventStream<Product> stream = await session.Events.FetchForWriting<Product>(sku, cancellationToken);
            stream.AppendOne(new ProductReservationReleased(sku, orderId, now));
        }

        reservation.AppendOne(new ReservationClosed(orderId, now));
        _logger.LogInformation("Closing the reservation of order {OrderId}.", orderId);
    }
}
