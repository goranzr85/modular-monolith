using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class SequenceGapTests : IClassFixture<ShopFactory>
{
    private const string Sku = "HEAD-01";

    private readonly ShopFactory _factory;

    public SequenceGapTests(ShopFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ANumberLostByARolledBackAppend_DoesNotStopPublishing()
    {
        HttpClient shopper = _factory.CreateShopper(Guid.NewGuid().ToString());
        await PlaceUntilPayableAsync(shopper);

        await LoseNumberAsync("orders.mt_events_sequence");
        await LoseNumberAsync("warehouse.mt_events_sequence");

        await PlaceUntilPayableAsync(shopper);
    }

    private async Task LoseNumberAsync(string sequence)
    {
        string connectionString = _factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("eshop")!;
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new("SELECT nextval(@sequence::regclass)", connection);
        command.Parameters.AddWithValue("sequence", sequence);
        await command.ExecuteScalarAsync();
    }

    private static async Task PlaceUntilPayableAsync(HttpClient shopper)
    {
        Guid orderId = Guid.NewGuid();
        decimal price = (await shopper.GetFromJsonAsync<JsonElement>($"/api/products/{Sku}")).GetProperty("price").GetDecimal();
        object order = new
        {
            orderId,
            items = new[] { new { sku = Sku, quantity = 1, price } },
            recipient = "Ana Doe",
            shippingAddress = new { street = "123 Main St", city = "Springfield", state = "IL", zip = "62704" }
        };

        await EventuallyAsync(async () => (await shopper.PostAsJsonAsync("/api/my/orders", order)).IsSuccessStatusCode);
        await EventuallyAsync(async () => (await shopper.GetAsync($"/api/my/payments/{orderId}")).IsSuccessStatusCode);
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
