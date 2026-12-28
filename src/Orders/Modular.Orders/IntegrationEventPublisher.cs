using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modular.Common;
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
            using IDisposable step = OrderTracing.Start(logger, "order event publish", @event.StreamId);

            object? message = @event.Data switch
            {
                OrderPlaced placed => new ReserveStock(placed.OrderId,
                    placed.Items.Select(item => new ReserveStockItem(item.Sku, item.Quantity)).ToArray()),
                OrderStockReserved reserved => await RequestPaymentAsync(reserved, operations, cancellationToken),
                OrderPaid paid => await DescribeAsync(paid, operations, cancellationToken),
                OrderShipped shipped => await DescribeAsync(shipped, operations, cancellationToken),
                OrderCanceled canceled => await DescribeAsync(canceled, operations, cancellationToken),
                _ => null
            };

            if (message is not null)
            {
                await publisher.PublishUntilConfirmedAsync(message, @event.Id, @event.CorrelationId, logger, cancellationToken);
            }
            else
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

    private static async Task<OrderPaidIntegrationEvent> DescribeAsync(OrderPaid paid, IDocumentOperations operations,
        CancellationToken cancellationToken)
    {
        Order order = await LoadAsync(paid.OrderId, operations, cancellationToken);

        return new OrderPaidIntegrationEvent(order.Id, order.CustomerId, Describe(order.Items), order.Total, order.Recipient,
            Describe(order.ShippingAddress));
    }

    private static async Task<OrderCanceledIntegrationEvent> DescribeAsync(OrderCanceled canceled, IDocumentOperations operations,
        CancellationToken cancellationToken)
    {
        Order order = await LoadAsync(canceled.OrderId, operations, cancellationToken);

        return new OrderCanceledIntegrationEvent(order.Id, order.CustomerId, canceled.Reason, canceled.MissingSkus, order.WasPaid,
            Describe(order.Items), order.Total);
    }

    private static async Task<OrderShippedIntegrationEvent> DescribeAsync(OrderShipped shipped, IDocumentOperations operations,
        CancellationToken cancellationToken)
    {
        Order order = await LoadAsync(shipped.OrderId, operations, cancellationToken);

        return new OrderShippedIntegrationEvent
        {
            OrderId = order.Id,
            CustomerId = order.CustomerId,
            ShippedDate = DateOnly.FromDateTime(shipped.OccurredAt.UtcDateTime),
            Products = order.Items.Select(item => (item.Name, item.Quantity, Price.FromPersistedValue(item.Price))).ToArray(),
            TotalAmounts = Price.FromPersistedValue(order.Total),
            Recipient = order.Recipient,
            ShippingAddress = Describe(order.ShippingAddress)
        };
    }

    private static OrderedItem[] Describe(OrderItem[] items) =>
        items.Select(item => new OrderedItem(item.Sku, item.Name, item.Price, item.Quantity)).ToArray();

    private static ShippedTo? Describe(ShippingAddress? address) =>
        address is null ? null : new ShippedTo(address.Street, address.City, address.State, address.Zip);

    private static async Task<RequestPayment> RequestPaymentAsync(OrderStockReserved reserved, IDocumentOperations operations,
        CancellationToken cancellationToken)
    {
        Order order = await LoadAsync(reserved.OrderId, operations, cancellationToken);

        return new RequestPayment(order.Id, order.CustomerId, order.Total);
    }

    private static async Task<Order> LoadAsync(Guid orderId, IDocumentOperations operations, CancellationToken cancellationToken) =>
        await operations.Events.AggregateStreamAsync<Order>(orderId, token: cancellationToken)
            ?? throw new InvalidOperationException($"Order {orderId} has no events.");
}
