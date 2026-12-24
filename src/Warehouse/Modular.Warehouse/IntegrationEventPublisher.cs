using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Warehouse.IntegrationEvents;
using Modular.Warehouse.SourceModels;

namespace Modular.Warehouse;
internal sealed class IntegrationEventPublisher : SubscriptionBase
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly IServiceProvider _serviceProvider;

    public IntegrationEventPublisher(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public override async Task<IChangeListener> ProcessEventsAsync(EventRange page, ISubscriptionController controller,
        IDocumentOperations operations, CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();

        var publisher = scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<IntegrationEventPublisher>>();

        foreach (var @event in page.Events)
        {
            IIntegrationEvent? message = @event.Data switch
            {
                DecreasedProductQuantity decreasedProductQuantity => new ProductQuantityDecreasedInWarehouseIntegrationEvent
                {
                    Sku = decreasedProductQuantity.Sku,
                    Quantity = decreasedProductQuantity.Quantity,
                    OccuredOnUtc = decreasedProductQuantity.OccuredOnUtc
                },
                IncreasedProductQuantity increasedProductQuantity => new ProductQuantityIncreasedInWarehouseIntegrationEvent
                {
                    Sku = increasedProductQuantity.Sku,
                    Quantity = increasedProductQuantity.Quantity,
                    OccuredOnUtc = increasedProductQuantity.OccuredOnUtc
                },
                ProductReceived productReceived => new ProductQuantityIncreasedInWarehouseIntegrationEvent
                {
                    Sku = productReceived.Sku,
                    Quantity = productReceived.Quantity,
                    OccuredOnUtc = productReceived.OccuredOnUtc
                },
                ProductShipped productShipped => new ProductShippedIntegrationEvent
                {
                    Sku = productShipped.Sku,
                    Quantity = productShipped.Quantity,
                    OccuredOnUtc = productShipped.OccuredOnUtc
                },
                ReservationMade reservationMade => new StockReservedIntegrationEvent(reservationMade.OrderId),
                ReservationRejected reservationRejected => new StockReservationRejectedIntegrationEvent(
                    reservationRejected.OrderId, reservationRejected.MissingSkus),
                _ => null
            };

            if (message is not null)
            {
                await PublishUntilConfirmedAsync(publisher, logger, message, @event, cancellationToken);
            }
            else if (@event.Data is not (ProductCreated or ProductDetailsChanged or ProductDelisted
                or ProductReserved or ProductReservationReleased or ReservationClosed))
            {
                string eventType = @event.Data.GetType().Name;
                logger.LogError("Event {EventId} of type {EventType} has no integration event mapping; recorded as failed.",
                    @event.Id, eventType);
                operations.Store(new UnpublishedEvent
                {
                    Id = @event.Id,
                    EventType = eventType,
                    Error = "No integration event mapping."
                });
            }
        }

        return NullChangeListener.Instance;
    }

    private static async Task PublishUntilConfirmedAsync(IIntegrationEventPublisher publisher, ILogger logger,
        IIntegrationEvent message, IEvent @event, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await publisher.PublishAsync(message, @event.Id, @event.CorrelationId, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Publishing event {EventId} failed; trying again.", @event.Id);
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }
}
