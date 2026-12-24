using JasperFx.Events;
using Marten;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Reservations.Models;

namespace Modular.Warehouse.UseCases.Reservations.Reserve;

internal sealed class ReserveStockHandler : IIntegrationEventConsumer<ReserveStock>
{
    private readonly IWarehouseStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReserveStockHandler> _logger;

    public ReserveStockHandler(IWarehouseStore store, TimeProvider timeProvider, ILogger<ReserveStockHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task ConsumeAsync(ReserveStock message, CancellationToken cancellationToken) =>
        StockTransaction.RunAsync(_store, session => ReserveAsync(session, message, cancellationToken), cancellationToken);

    private async Task ReserveAsync(IDocumentSession session, ReserveStock message, CancellationToken cancellationToken)
    {
        IEventStream<Reservation> reservation = await session.Events
            .FetchForWriting<Reservation>(Reservation.StreamKey(message.OrderId), cancellationToken);

        if (reservation.Aggregate is not null)
        {
            _logger.LogInformation("Order {OrderId} already has a reservation that is {Status}; ignored.",
                message.OrderId, reservation.Aggregate.Status);
            return;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        List<(ReserveStockItem Item, IEventStream<Product> Stream)> lines = [];

        foreach (ReserveStockItem item in message.Items.OrderBy(i => i.Sku, StringComparer.Ordinal))
        {
            IEventStream<Product> stream = await session.Events.FetchForWriting<Product>(item.Sku, cancellationToken);

            if (stream.Aggregate is null)
            {
                throw new InvalidOperationException($"Order {message.OrderId} asks for the unknown product '{item.Sku}'.");
            }

            lines.Add((item, stream));
        }

        string[] missingSkus = lines
            .Where(line => line.Stream.Aggregate!.IsDelisted || line.Stream.Aggregate.Available < line.Item.Quantity)
            .Select(line => line.Item.Sku)
            .ToArray();

        if (missingSkus.Length > 0)
        {
            reservation.AppendOne(new ReservationRejected(message.OrderId, missingSkus, now));
            _logger.LogInformation("Stock for order {OrderId} is missing: {MissingSkus}.", message.OrderId, missingSkus);
            return;
        }

        foreach ((ReserveStockItem item, IEventStream<Product> stream) in lines)
        {
            stream.AppendOne(new ProductReserved(item.Sku, message.OrderId, item.Quantity, now));
        }

        reservation.AppendOne(new ReservationMade(message.OrderId,
            lines.Select(line => new ReservedItem(line.Item.Sku, line.Item.Quantity)).ToArray(), now));
        _logger.LogInformation("Reserving stock for order {OrderId}.", message.OrderId);
    }
}
