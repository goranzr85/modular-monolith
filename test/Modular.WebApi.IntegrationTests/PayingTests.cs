using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class PayingTests : IClassFixture<ShopFactory>
{
    private static readonly object Address = new { street = "123 Main St", city = "Springfield", state = "IL", zip = "62704" };

    private readonly ShopFactory _factory;

    public PayingTests(ShopFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AnOrder_IsDeclinedThenPaidThenCanceledAndRefunded()
    {
        HttpClient shopper = Shopper();
        HttpClient operatorClient = _factory.CreateShopClient("order:view", "order:cancel", "payment:view");
        Guid orderId = await PayableOrderAsync(shopper);
        JsonElement requested = await shopper.GetFromJsonAsync<JsonElement>($"/api/my/payments/{orderId}");

        HttpResponseMessage started = await shopper.PostAsync($"/api/my/payments/{orderId}/client-secret", null);
        HttpResponseMessage declined = await ReportAsync(shopper, orderId, false);
        string? afterDecline = await OrderStateAsync(shopper, orderId);
        HttpResponseMessage paid = await ReportAsync(shopper, orderId, true);
        await EventuallyAsync(async () => await OrderStateAsync(shopper, orderId) == "Paid");
        HttpResponseMessage paidAgain = await ReportAsync(shopper, orderId, true);
        HttpResponseMessage canceled = await operatorClient.PostAsync($"/api/orders/{orderId}/cancel", null);
        await EventuallyAsync(async () => await RefundStatusAsync(operatorClient, $"/api/payments/{orderId}") == "Completed");

        Assert.Equal("AwaitingPayment", requested.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        Assert.False(string.IsNullOrEmpty((await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("clientSecret").GetString()));
        Assert.Equal(HttpStatusCode.NoContent, declined.StatusCode);
        Assert.Equal("AwaitingPayment", afterDecline);
        Assert.Equal(HttpStatusCode.NoContent, paid.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, paidAgain.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, canceled.StatusCode);
        Assert.Equal("Completed", await RefundStatusAsync(shopper, $"/api/my/payments/{orderId}"));
    }

    [Fact]
    public async Task ACanceledUnpaidOrder_CannotBePaid()
    {
        HttpClient shopper = Shopper();
        Guid orderId = await PayableOrderAsync(shopper);
        await shopper.PostAsync($"/api/my/payments/{orderId}/client-secret", null);

        await shopper.PostAsync($"/api/my/orders/{orderId}/cancel", null);
        await EventuallyAsync(async () => (await shopper.GetFromJsonAsync<JsonElement>($"/api/my/payments/{orderId}"))
            .GetProperty("status").GetString() == "Canceled");

        Assert.Equal(HttpStatusCode.Conflict, (await shopper.PostAsync($"/api/my/payments/{orderId}/client-secret", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ReportAsync(shopper, orderId, true)).StatusCode);
    }

    [Fact]
    public async Task SomeoneElsesPayment_Gives404OnEveryRoute()
    {
        Guid orderId = await PayableOrderAsync(Shopper());
        HttpClient other = Shopper();

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/my/payments/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/my/payments/{orderId}/client-secret", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReportAsync(other, orderId, true)).StatusCode);
    }

    [Fact]
    public async Task AnOperator_ListsPaymentsByRefundStatus()
    {
        HttpClient operatorClient = _factory.CreateShopClient("payment:view");

        JsonElement failed = await operatorClient.GetFromJsonAsync<JsonElement>("/api/payments?refundStatus=Failed");

        Assert.Equal(0, failed.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await operatorClient.GetAsync("/api/payments?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await operatorClient.GetAsync($"/api/payments/{Guid.NewGuid()}")).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/payments")]
    [InlineData("GET", "/api/payments/11111111-1111-1111-1111-111111111111")]
    public async Task AShopper_CannotUseTheOperatorRoutes(string method, string url)
    {
        using HttpRequestMessage asShopper = new(new HttpMethod(method), url);
        using HttpRequestMessage asNobody = new(new HttpMethod(method), url);

        Assert.Equal(HttpStatusCode.Forbidden, (await Shopper().SendAsync(asShopper)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateShopClient().SendAsync(asNobody)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/my/payments/11111111-1111-1111-1111-111111111111")]
    [InlineData("POST", "/api/my/payments/11111111-1111-1111-1111-111111111111/client-secret")]
    [InlineData("POST", "/api/my/payments/11111111-1111-1111-1111-111111111111/fake-result")]
    public async Task TheShopperRoutes_NeedTheShopperPermission(string method, string url)
    {
        using HttpRequestMessage asOperator = new(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };
        using HttpRequestMessage asNobody = new(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };

        Assert.Equal(HttpStatusCode.Forbidden, (await _factory.CreateShopClient("payment:view").SendAsync(asOperator)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateShopClient().SendAsync(asNobody)).StatusCode);
    }

    private HttpClient Shopper() => _factory.CreateShopper(Guid.NewGuid().ToString());

    private static Task<HttpResponseMessage> ReportAsync(HttpClient shopper, Guid orderId, bool succeeded) =>
        shopper.PostAsJsonAsync($"/api/my/payments/{orderId}/fake-result", new { succeeded });

    private static async Task<string?> OrderStateAsync(HttpClient shopper, Guid orderId) =>
        (await shopper.GetFromJsonAsync<JsonElement>($"/api/my/orders/{orderId}")).GetProperty("state").GetString();

    private static async Task<string?> RefundStatusAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement>(url)).GetProperty("refundStatus").GetString();

    private async Task<Guid> PayableOrderAsync(HttpClient shopper)
    {
        Guid orderId = Guid.NewGuid();
        decimal price = (await _factory.CreateShopClient().GetFromJsonAsync<JsonElement>("/api/products/DOCK-01")).GetProperty("price").GetDecimal();
        object order = new { orderId, items = new[] { new { sku = "DOCK-01", quantity = 1, price } }, recipient = "Ana Doe", shippingAddress = Address };

        await EventuallyAsync(async () => (await shopper.PostAsJsonAsync("/api/my/orders", order)).IsSuccessStatusCode);
        await EventuallyAsync(async () => (await shopper.GetAsync($"/api/my/payments/{orderId}")).IsSuccessStatusCode);

        return orderId;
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
