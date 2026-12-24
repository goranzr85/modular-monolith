using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Marten;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class BrowsingTests : IClassFixture<ShopFactory>
{
    private readonly ShopFactory _factory;

    public BrowsingTests(ShopFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AFreshStart_ShowsTheSeedProductsWithImagesAndLabelsToEveryone()
    {
        HttpClient shopper = _factory.CreateShopClient();

        JsonElement first = await shopper.GetFromJsonAsync<JsonElement>("/api/products?search=from&pageSize=1");
        JsonElement page = await shopper.GetFromJsonAsync<JsonElement>("/api/products?search=MON-32");
        JsonElement secondPage = await shopper.GetFromJsonAsync<JsonElement>("/api/products?page=2");
        JsonElement labels = await shopper.GetFromJsonAsync<JsonElement>("/api/availability?sku=KEYB-01&sku=MON-32&sku=MIC-01");
        HttpResponseMessage image = await shopper.GetAsync(page.GetProperty("items")[0].GetProperty("imageUrl").GetString());

        Assert.Equal(0, first.GetProperty("totalCount").GetInt32());
        Assert.True(secondPage.GetProperty("totalCount").GetInt32() >= 24);
        Assert.NotEmpty(secondPage.GetProperty("items").EnumerateArray());
        Assert.Equal(["InStock", "FewLeft", "OutOfStock"], labels.EnumerateArray().Select(l => l.GetProperty("label").GetString()));
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/api/products", "items,page,pageSize,totalCount", "imageUrl,name,price,sku")]
    [InlineData("/api/products/MON-32", "description,imageUrl,name,price,sku,version", null)]
    [InlineData("/api/availability?sku=MON-32", "label,sku", null)]
    public async Task ThePublicApi_NeverReturnsAStockQuantity(string url, string fields, string? itemFields)
    {
        JsonElement body = await _factory.CreateShopClient().GetFromJsonAsync<JsonElement>(url);
        JsonElement root = body.ValueKind == JsonValueKind.Array ? body[0] : body;

        Assert.Equal(fields, Names(root));

        if (itemFields is not null)
        {
            Assert.Equal(itemFields, Names(root.GetProperty("items")[0]));
        }
    }

    [Theory]
    [InlineData("GET", "/api/stock")]
    [InlineData("GET", "/api/stock/MON-32")]
    [InlineData("POST", "/api/products")]
    [InlineData("PUT", "/api/products/MON-32")]
    [InlineData("PUT", "/api/products/MON-32/image")]
    public async Task OperatorEndpoints_RefuseNoTokenAndTheWrongPermission(string method, string url)
    {
        using HttpRequestMessage anonymous = new(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };
        using HttpRequestMessage wrong = new(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) };

        HttpResponseMessage anonymousResponse = await _factory.CreateShopClient().SendAsync(anonymous);
        HttpResponseMessage wrongResponse = await _factory.CreateShopClient("order:view").SendAsync(wrong);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, wrongResponse.StatusCode);
    }

    [Fact]
    public async Task ADuplicateSku_AndAFileThatIsNotAnImage_AreRefused()
    {
        HttpClient operatorClient = _factory.CreateShopClient("catalog:create", "catalog:update");
        object product = new { sku = "KEYB-01", name = "Another", description = "Another.", price = 1m };

        HttpResponseMessage duplicate = await operatorClient.PostAsJsonAsync("/api/products", product);
        HttpResponseMessage text = await operatorClient.PutAsync("/api/products/KEYB-01/image", new StringContent("text"));
        HttpResponseMessage page = await operatorClient.GetAsync("/api/products?pageSize=101");

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, text.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
    }

    [Fact]
    public async Task AChangedNameAndPrice_ReachTheCopiesInOrdersAndWarehouse_AndAnOldVersionGives409()
    {
        HttpClient operatorClient = _factory.CreateShopClient("catalog:update", "warehouse:view");
        object change = new { name = "Renamed desk mat", description = "New.", price = 21.5m, version = 1 };

        HttpResponseMessage first = await operatorClient.PutAsJsonAsync("/api/products/MAT-01", change);
        HttpResponseMessage second = await operatorClient.PutAsJsonAsync("/api/products/MAT-01", change);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        await EventuallyAsync(async services =>
        {
            var copy = await services.GetRequiredService<Modular.Orders.OrderDbContext>()
                .Database.SqlQuery<string>($"""SELECT "Name" || ' ' || "Price" AS "Value" FROM "Orders"."Products" WHERE "SKU" = 'MAT-01'""")
                .AsAsyncEnumerable().ToListAsync();

            return copy.Count == 1 && copy[0].StartsWith("Renamed desk mat 21.5", StringComparison.Ordinal);
        });
        await EventuallyAsync(async services =>
        {
            await using IQuerySession session = services.GetRequiredService<Modular.Warehouse.IWarehouseStore>().QuerySession();
            JsonElement stock = await operatorClient.GetFromJsonAsync<JsonElement>("/api/stock/MAT-01");

            return stock.GetProperty("name").GetString() == "Renamed desk mat" && stock.GetProperty("onHand").GetInt32() == 90;
        });
    }

    [Fact]
    public async Task AWriteOffOfReservedStock_Gives409WithTheOrdersThatHoldIt()
    {
        HttpClient operatorClient = _factory.CreateShopClient("warehouse:view", "warehouse:update");
        Guid orderId = Guid.NewGuid();
        await _factory.Services.GetRequiredService<IIntegrationEventPublisher>()
            .PublishAsync(new ReserveStock(orderId, [new ReserveStockItem("ARM-01", 17)]));
        await EventuallyAsync(async _ =>
        {
            JsonElement stock = await operatorClient.GetFromJsonAsync<JsonElement>("/api/stock/ARM-01");

            return stock.GetProperty("available").GetInt32() == 1
                && stock.GetProperty("reservations")[0].GetProperty("orderId").GetGuid() == orderId;
        });

        HttpResponseMessage refused = await operatorClient.PostAsJsonAsync("/api/stock/ARM-01/decrease",
            new { quantity = 2, reason = "Damaged" });
        JsonElement problem = await refused.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(orderId, problem.GetProperty("orderIds")[0].GetGuid());
        Assert.Contains(orderId.ToString()[..8], problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    private async Task EventuallyAsync(Func<IServiceProvider, Task<bool>> condition)
    {
        for (int attempt = 0; attempt < 120; attempt++)
        {
            await using AsyncServiceScope scope = _factory.Services.CreateAsyncScope();

            if (await condition(scope.ServiceProvider))
            {
                return;
            }

            await Task.Delay(250);
        }

        Assert.Fail("The condition was not met in 30 seconds.");
    }

    private static string Names(JsonElement element) =>
        string.Join(',', element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
}
