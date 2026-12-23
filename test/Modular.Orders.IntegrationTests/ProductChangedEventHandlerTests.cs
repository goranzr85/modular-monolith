using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Modular.Catalog.IntegrationEvents;
using Modular.Orders.UseCases.Common;
using Modular.Orders.UseCases.Products.Changed;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrderDatabaseCollection))]
public sealed class ProductChangedEventHandlerTests
{
    private readonly OrderDatabaseFixture _fixture;

    public ProductChangedEventHandlerTests(OrderDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Consume_CreatesTheCopyUpdatesItAndIgnoresOlderVersions()
    {
        string sku = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();

        await ConsumeAsync(new ProductChangedIntegrationEvent(sku, "First", "Description.", 10m, 1));
        await ConsumeAsync(new ProductChangedIntegrationEvent(sku, "Third", "Description.", 30m, 3));
        await ConsumeAsync(new ProductChangedIntegrationEvent(sku, "Second", "Description.", 20m, 2));
        await ConsumeAsync(new ProductChangedIntegrationEvent(sku, "Third", "Description.", 30m, 3));

        Product product = await OrderTestHelpers.RunAsync(_fixture, services =>
            services.GetRequiredService<OrderDbContext>().Products.AsNoTracking().SingleAsync(p => p.SKU == sku));

        Assert.Equal("Third", product.Name);
        Assert.Equal(30m, (decimal)product.Price);
        Assert.Equal(3, product.Version);
    }

    private Task ConsumeAsync(ProductChangedIntegrationEvent message) => OrderTestHelpers.RunAsync(_fixture, async services =>
    {
        ProductChangedEventHandler handler = new(services.GetRequiredService<OrderDbContext>(),
            NullLogger<ProductChangedEventHandler>.Instance);

        await handler.ConsumeAsync(message, CancellationToken.None);
    });
}
