using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class OrderingTests : IClassFixture<ShopFactory>
{
    private static readonly object Address = new { street = "123 Main St", city = "Springfield", state = "IL", zip = "62704" };

    private readonly ShopFactory _factory;

    public OrderingTests(ShopFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AnOrderForAvailableProducts_ReachesAwaitingPayment_AndACancellationReturnsTheStock()
    {
        HttpClient shopper = Shopper();
        Guid orderId = Guid.NewGuid();

        HttpResponseMessage placed = await PlaceAsync(shopper, orderId, ("DOCK-01", 2), ("HUB-01", 3));
        JsonElement waiting = await UntilAsync(shopper, orderId, "AwaitingPayment");
        (int Reserved, int Available) dock = await StockAsync("DOCK-01");
        (int Reserved, int Available) hub = await StockAsync("HUB-01");
        HttpResponseMessage canceled = await shopper.PostAsync($"/api/my/orders/{orderId}/cancel", null);
        JsonElement afterwards = await UntilAsync(shopper, orderId, "Canceled");

        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        Assert.Equal($"/api/my/orders/{orderId}", placed.Headers.Location?.ToString());
        Assert.Equal(TimeSpan.FromMinutes(30),
            waiting.GetProperty("paymentDeadline").GetDateTimeOffset() - waiting.GetProperty("stockReservedAt").GetDateTimeOffset());
        Assert.Equal(((2, 23), (3, 77)), (dock, hub));
        Assert.Equal(HttpStatusCode.NoContent, canceled.StatusCode);
        Assert.Equal("CanceledByCustomer", afterwards.GetProperty("cancellationReason").GetString());
        await EventuallyAsync(async () => await StockAsync("DOCK-01") == (0, 25) && await StockAsync("HUB-01") == (0, 80));
    }

    [Fact]
    public async Task WhenOneItemIsMissing_TheOrderIsCanceledWithIt_AndNothingIsReserved()
    {
        HttpClient shopper = Shopper();
        Guid orderId = Guid.NewGuid();

        await PlaceAsync(shopper, orderId, ("LAMP-01", 1), ("MIC-01", 1));
        JsonElement canceled = await UntilAsync(shopper, orderId, "Canceled");

        Assert.Equal("OutOfStock", canceled.GetProperty("cancellationReason").GetString());
        Assert.Equal(["MIC-01"], canceled.GetProperty("missingSkus").EnumerateArray().Select(sku => sku.GetString()));
        Assert.Equal((0, 45), await StockAsync("LAMP-01"));
    }

    [Fact]
    public async Task AChangedPrice_Gives409WithTheCurrentPrices_AndTheSameIdCanBeUsedAgain()
    {
        HttpClient shopper = Shopper();
        Guid orderId = Guid.NewGuid();
        decimal price = await PriceAsync("CAM-01");
        await PlaceAsync(shopper, Guid.NewGuid(), ("CAM-01", 1));

        HttpResponseMessage refused = await SendAsync(shopper, orderId, new { sku = "CAM-01", quantity = 1, price = price + 1 });
        JsonElement problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        HttpResponseMessage missing = await shopper.GetAsync($"/api/my/orders/{orderId}");
        HttpResponseMessage accepted = await PlaceAsync(shopper, orderId, ("CAM-01", 1));
        HttpResponseMessage repeated = await PlaceAsync(shopper, orderId, ("CAM-01", 1));

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("CAM-01", problem.GetProperty("prices")[0].GetProperty("sku").GetString());
        Assert.Equal(price, problem.GetProperty("prices")[0].GetProperty("price").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
    }

    [Fact]
    public async Task SomeoneElsesOrder_Gives404OnEveryRoute_AndIsNotListed()
    {
        Guid orderId = Guid.NewGuid();
        HttpClient owner = Shopper();
        HttpClient other = Shopper();
        await PlaceAsync(owner, orderId, ("STAND-01", 1));

        JsonElement list = await other.GetFromJsonAsync<JsonElement>("/api/my/orders");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/my/orders/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/my/orders/{orderId}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PlaceAsync(other, orderId, ("STAND-01", 1))).StatusCode);
        Assert.Equal(0, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await owner.GetFromJsonAsync<JsonElement>("/api/my/orders")).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task AnOperator_FindsAndCancelsAnyOrder()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();
        await PlaceAsync(_factory.CreateShopper(customerId.ToString()), orderId, ("BAG-15", 1));
        HttpClient operatorClient = _factory.CreateShopClient("order:view", "order:cancel");

        HttpResponseMessage canceled = await operatorClient.PostAsync($"/api/orders/{orderId}/cancel", null);
        HttpResponseMessage repeated = await operatorClient.PostAsync($"/api/orders/{orderId}/cancel", null);
        JsonElement found = await operatorClient.GetFromJsonAsync<JsonElement>(
            $"/api/orders?state=Canceled&customerId={customerId}&search={orderId.ToString()[..8]}");
        JsonElement order = await operatorClient.GetFromJsonAsync<JsonElement>($"/api/orders/{orderId}");

        Assert.Equal(HttpStatusCode.NoContent, canceled.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.Equal(orderId, Assert.Single(found.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal("CanceledByOperator", order.GetProperty("cancellationReason").GetString());
    }

    [Theory]
    [InlineData("GET", "/api/orders")]
    [InlineData("GET", "/api/orders/11111111-1111-1111-1111-111111111111")]
    [InlineData("POST", "/api/orders/11111111-1111-1111-1111-111111111111/cancel")]
    public async Task AShopper_CannotUseTheOperatorRoutes(string method, string url)
    {
        using HttpRequestMessage asShopper = new(new HttpMethod(method), url);
        using HttpRequestMessage asNobody = new(new HttpMethod(method), url);

        Assert.Equal(HttpStatusCode.Forbidden, (await Shopper().SendAsync(asShopper)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateShopClient().SendAsync(asNobody)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/my/orders")]
    [InlineData("POST", "/api/my/orders")]
    [InlineData("GET", "/api/my/orders/11111111-1111-1111-1111-111111111111")]
    [InlineData("POST", "/api/my/orders/11111111-1111-1111-1111-111111111111/cancel")]
    public async Task TheShopperRoutes_NeedTheShopperPermission(string method, string url)
    {
        using HttpRequestMessage asOperator = new(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };
        using HttpRequestMessage asNobody = new(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };

        Assert.Equal(HttpStatusCode.Forbidden, (await _factory.CreateShopClient("order:view", "order:cancel").SendAsync(asOperator)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateShopClient().SendAsync(asNobody)).StatusCode);
    }

    private HttpClient Shopper() => _factory.CreateShopper(Guid.NewGuid().ToString());

    private async Task<decimal> PriceAsync(string sku) =>
        (await _factory.CreateShopClient().GetFromJsonAsync<JsonElement>($"/api/products/{sku}")).GetProperty("price").GetDecimal();

    private async Task<(int Reserved, int Available)> StockAsync(string sku)
    {
        JsonElement stock = await _factory.CreateShopClient("warehouse:view").GetFromJsonAsync<JsonElement>($"/api/stock/{sku}");

        return (stock.GetProperty("reserved").GetInt32(), stock.GetProperty("available").GetInt32());
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient shopper, Guid orderId, params object[] items) =>
        shopper.PostAsJsonAsync("/api/my/orders", new { orderId, items, recipient = "Ana Doe", shippingAddress = Address });

    private async Task<HttpResponseMessage> PlaceAsync(HttpClient shopper, Guid orderId, params (string Sku, int Quantity)[] items)
    {
        List<object> priced = [];

        foreach ((string sku, int quantity) in items)
        {
            priced.Add(new { sku, quantity, price = await PriceAsync(sku) });
        }

        HttpResponseMessage response = null!;

        await EventuallyAsync(async () =>
        {
            response = await SendAsync(shopper, orderId, priced.ToArray());
            Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);

            return !(await response.Content.ReadAsStringAsync()).Contains("unknownSkus", StringComparison.Ordinal);
        });

        return response;
    }

    private static async Task<JsonElement> UntilAsync(HttpClient shopper, Guid orderId, string state)
    {
        JsonElement order = default;

        await EventuallyAsync(async () =>
        {
            order = await shopper.GetFromJsonAsync<JsonElement>($"/api/my/orders/{orderId}");

            return order.GetProperty("state").GetString() == state;
        });

        return order;
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (int attempt = 0; attempt < 120; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(250);
        }

        Assert.Fail("The condition was not met in 30 seconds.");
    }
}
