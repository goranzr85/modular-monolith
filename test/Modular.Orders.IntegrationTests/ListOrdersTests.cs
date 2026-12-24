using ErrorOr;
using Modular.Common;
using Modular.Orders.UseCases.Orders.List;
using Modular.Orders.UseCases.Orders.Models;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrdersCollection))]
public sealed class ListOrdersTests
{
    private readonly OrdersFixture _orders;

    public ListOrdersTests(OrdersFixture orders)
    {
        _orders = orders;
    }

    [Fact]
    public async Task Orders_AreListedNewestFirstInPages()
    {
        Guid customerId = Guid.NewGuid();
        List<Guid> placed = [];

        for (int i = 0; i < 3; i++)
        {
            placed.Add((await _orders.PlaceAsync(customerId)).Id);
        }

        PagedResult<OrderListItem> first = await ListAsync(new ListOrdersQuery(1, 2, CustomerId: customerId));
        PagedResult<OrderListItem> second = await ListAsync(new ListOrdersQuery(2, 2, CustomerId: customerId));

        Assert.Equal((3, 3), (first.TotalCount, second.TotalCount));
        Assert.Equal(Enumerable.Reverse(placed), first.Items.Concat(second.Items).Select(order => order.Id));
    }

    [Fact]
    public async Task Orders_AreFilteredByStateAndFoundByNumberOrRecipient()
    {
        Guid customerId = Guid.NewGuid();
        OrderView ana = await _orders.PlaceAsync(customerId, "Ana 100% Doe");
        OrderView bob = await _orders.PlaceAsync(customerId, "Bob Roe");
        await _orders.ReserveAsync(bob.Id);

        Assert.Equal([bob.Id], await IdsAsync(state: OrderState.AwaitingPayment));
        Assert.Equal([ana.Id], await IdsAsync(state: OrderState.Placed));
        Assert.Equal([bob.Id], await IdsAsync(search: bob.Number.ToUpperInvariant()));
        Assert.Equal([ana.Id], await IdsAsync(search: "ana"));
        Assert.Equal([ana.Id], await IdsAsync(search: "%"));
        Assert.Empty(await IdsAsync(search: "_"));

        async Task<Guid[]> IdsAsync(string? search = null, OrderState? state = null) =>
            (await ListAsync(new ListOrdersQuery(null, null, search, state, customerId))).Items.Select(order => order.Id).ToArray();
    }

    private async Task<PagedResult<OrderListItem>> ListAsync(ListOrdersQuery query)
    {
        ErrorOr<PagedResult<OrderListItem>> result = await _orders.RunAsync<ListOrdersQueryHandler, ErrorOr<PagedResult<OrderListItem>>>(
            handler => handler.Handle(query, CancellationToken.None));

        return result.Value;
    }
}
