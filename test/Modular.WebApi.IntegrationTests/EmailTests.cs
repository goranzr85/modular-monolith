using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class EmailTests : IClassFixture<ShopFactory>, IAsyncLifetime
{
    private const string Sku = "LAMP-01";

    private static readonly object Home = new { street = "8 Parcel Way", city = "Springfield", state = "IL", zip = "62704" };

    private readonly IContainer _mailpit = new ContainerBuilder("axllent/mailpit:v1.35.1")
        .WithPortBinding(1025, true)
        .WithPortBinding(8025, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(8025).ForPath("/readyz")))
        .Build();

    private readonly ShopFactory _factory;
    private readonly HttpClient _inbox = new();
    private readonly string _address = $"{Guid.NewGuid():N}@example.test";
    private WebApplicationFactory<Program> _host = null!;

    public EmailTests(ShopFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        await _mailpit.StartAsync();
        _host = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Email:Host", _mailpit.Hostname);
            builder.UseSetting("Email:Port", _mailpit.GetMappedPublicPort(1025).ToString());
        });
    }

    public async Task DisposeAsync()
    {
        await _host.DisposeAsync();
        await _mailpit.DisposeAsync();
        _inbox.Dispose();
    }

    [Fact]
    public async Task AShopper_GetsAnEmailForThePaymentTheShipmentTheCancellationAndTheRefund()
    {
        HttpClient shopper = Client("customer:own order:place order:own payment:own");
        shopper.DefaultRequestHeaders.Add("X-Test-Subject", Guid.NewGuid().ToString());
        shopper.DefaultRequestHeaders.Add("X-Test-Email", _address);
        HttpClient operatorClient = Client("order:ship order:cancel");
        (await shopper.PutAsJsonAsync("/api/my/profile", new { firstName = "Ana", middleName = (string?)null, lastName = "Doe", phone = (string?)null, shippingAddress = Home }))
            .EnsureSuccessStatusCode();

        Guid shipped = await PaidOrderAsync(shopper);
        (await operatorClient.PostAsync($"/api/orders/{shipped}/ship", null)).EnsureSuccessStatusCode();
        Guid canceled = await PaidOrderAsync(shopper);
        (await operatorClient.PostAsync($"/api/orders/{canceled}/cancel", null)).EnsureSuccessStatusCode();

        string[] expected =
        [
            $"Order {Number(shipped)} is confirmed",
            $"Order {Number(shipped)} has shipped",
            $"Order {Number(canceled)} is confirmed",
            $"Order {Number(canceled)} was canceled",
            $"Your money for order {Number(canceled)} was returned"
        ];
        await EventuallyAsync(async () => (await SubjectsAsync()).Length >= expected.Length);
        Assert.Equal(expected.Order(), (await SubjectsAsync()).Order());
    }

    private static string Number(Guid orderId) => orderId.ToString()[..8];

    private HttpClient Client(string permissions)
    {
        HttpClient client = _host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Test-Permissions", permissions);

        return client;
    }

    private static async Task<Guid> PaidOrderAsync(HttpClient shopper)
    {
        Guid orderId = Guid.NewGuid();
        decimal price = (await shopper.GetFromJsonAsync<JsonElement>($"/api/products/{Sku}")).GetProperty("price").GetDecimal();
        object order = new { orderId, items = new[] { new { sku = Sku, quantity = 1, price } }, recipient = "Ana Doe", shippingAddress = Home };

        await EventuallyAsync(async () => (await shopper.PostAsJsonAsync("/api/my/orders", order)).IsSuccessStatusCode);
        await EventuallyAsync(async () => (await shopper.GetAsync($"/api/my/payments/{orderId}")).IsSuccessStatusCode);
        (await shopper.PostAsync($"/api/my/payments/{orderId}/client-secret", null)).EnsureSuccessStatusCode();
        (await shopper.PostAsJsonAsync($"/api/my/payments/{orderId}/fake-result", new { succeeded = true })).EnsureSuccessStatusCode();
        await EventuallyAsync(async () =>
            (await shopper.GetFromJsonAsync<JsonElement>($"/api/my/orders/{orderId}")).GetProperty("state").GetString() == "Paid");

        return orderId;
    }

    private async Task<string[]> SubjectsAsync()
    {
        string query = Uri.EscapeDataString($"to:\"{_address}\"");
        JsonElement found = await _inbox.GetFromJsonAsync<JsonElement>(
            $"http://{_mailpit.Hostname}:{_mailpit.GetMappedPublicPort(8025)}/api/v1/search?query={query}");

        return found.GetProperty("messages").EnumerateArray().Select(email => email.GetProperty("Subject").GetString()!).ToArray();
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
