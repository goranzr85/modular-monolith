using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Warehouse.IntegrationEvents;
using Modular.Warehouse.SourceModels;

namespace Modular.Warehouse;
internal sealed class IntegrationEventPublisher : SubscriptionBase
{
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
                ReservationMade reservationMade => new StockReservedIntegrationEvent(reservationMade.OrderId),
                ReservationRejected reservationRejected => new StockReservationRejectedIntegrationEvent(
                    reservationRejected.OrderId, reservationRejected.MissingSkus),
                _ => null
            };

            if (message is not null)
            {
                await publisher.PublishUntilConfirmedAsync(message, @event.Id, @event.CorrelationId, logger, cancellationToken);
            }
            else if (@event.Data is not (ProductCreated or ProductDetailsChanged or ProductDelisted
                or ProductReceived or IncreasedProductQuantity or DecreasedProductQuantity
                or ProductReserved or ProductReservationReleased or ReservedProductShipped or ReservationClosed))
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
}
