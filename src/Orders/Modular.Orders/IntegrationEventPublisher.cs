using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders;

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
        using IServiceScope scope = _serviceProvider.CreateScope();

        IIntegrationEventPublisher publisher = scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>();
        ILogger logger = scope.ServiceProvider.GetRequiredService<ILogger<IntegrationEventPublisher>>();

        foreach (IEvent @event in page.Events)
        {
            object? message = @event.Data switch
            {
                OrderPlaced placed => new ReserveStock(placed.OrderId,
                    placed.Items.Select(item => new ReserveStockItem(item.Sku, item.Quantity)).ToArray()),
                OrderCanceled canceled => await DescribeAsync(canceled, operations, cancellationToken),
                _ => null
            };

            if (message is not null)
            {
                await publisher.PublishUntilConfirmedAsync(message, @event.Id, @event.CorrelationId, logger, cancellationToken);
            }
            else if (@event.Data is not OrderStockReserved)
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

    private static async Task<OrderCanceledIntegrationEvent> DescribeAsync(OrderCanceled canceled, IDocumentOperations operations,
        CancellationToken cancellationToken)
    {
        Order order = await operations.Events.AggregateStreamAsync<Order>(canceled.OrderId, token: cancellationToken)
            ?? throw new InvalidOperationException($"Order {canceled.OrderId} has no events.");

        return new OrderCanceledIntegrationEvent(order.Id, order.CustomerId, canceled.Reason, canceled.MissingSkus, order.WasPaid,
            order.Items.Select(item => new OrderedItem(item.Sku, item.Name, item.Price, item.Quantity)).ToArray(), order.Total);
    }
}
