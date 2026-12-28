using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Orders.UseCases.Orders.PaymentSucceeded;
using Modular.Payments.IntegrationEvents;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrdersCollection))]
public sealed class OrderPaidMessageTests
{
    private readonly OrdersFixture _orders;

    public OrderPaidMessageTests(OrdersFixture orders)
    {
        _orders = orders;
    }

    [Fact]
    public async Task APaidOrder_IsPublishedWithWhatTheEmailNeeds()
    {
        OrderView order = await _orders.PlaceAsync();
        await _orders.ReserveAsync(order.Id);
        var receive = await _orders.ListenAsync<OrderPaidIntegrationEvent>();

        await _orders.RunAsync<PaymentSucceededHandler>(handler =>
            handler.ConsumeAsync(new PaymentSucceededIntegrationEvent(order.Id, Guid.NewGuid()), CancellationToken.None));

        var published = await receive(message => message.OrderId == order.Id);
        Assert.NotNull(published);
        Assert.Equal((await _orders.EventsAsync(order.Id))[^1].Id.ToString(), published.MessageId);
        Assert.Equal((order.CustomerId, 20m, "Ana Doe"), (published.Message.CustomerId, published.Message.Total, published.Message.Recipient));
        Assert.Equal(new ShippedTo("123 Main St", "Springfield", "IL", "62704"), published.Message.ShippingAddress);
        Assert.Equal(order.Items.Select(item => new OrderedItem(item.Sku, item.Name, item.Price, item.Quantity)), published.Message.Items);
    }
}
