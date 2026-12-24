using ErrorOr;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Modular.Catalog.IntegrationEvents;
using Modular.Common;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Stock.Availability;
using Modular.Warehouse.UseCases.Stock.List;
using Xunit;

namespace Modular.Warehouse.IntegrationTests;

[Collection(nameof(WarehouseDatabaseCollection))]
public sealed class StockQueryTests
{
    private readonly WarehouseDatabaseFixture _fixture;

    public StockQueryTests(WarehouseDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Availability_LabelsEachSkuAndAnUnknownOneIsOutOfStock()
    {
        await using WarehouseTestApp app = await _fixture.CreateAppAsync();
        IWarehouseStore store = app.Services.GetRequiredService<IWarehouseStore>();
        string plenty = await SeedAsync(store, 6);
        string few = await SeedAsync(store, 5);
        string none = await SeedAsync(store, 0);
        string unknown = WarehouseTestHelpers.NewSku();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        ErrorOr<List<ProductAvailability>> result = await scope.ServiceProvider.GetRequiredService<GetAvailabilityQueryHandler>()
            .Handle(new GetAvailabilityQuery([plenty, few, none, unknown, plenty]), CancellationToken.None);

        Assert.Equal(
            [
                new ProductAvailability(plenty, StockLabel.InStock),
                new ProductAvailability(few, StockLabel.FewLeft),
                new ProductAvailability(none, StockLabel.OutOfStock),
                new ProductAvailability(unknown, StockLabel.OutOfStock)
            ],
            result.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Availability_ForNoneOrTooManySkus_IsRefused(int count)
    {
        await using WarehouseTestApp app = await _fixture.CreateAppAsync();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        string[] skus = Enumerable.Range(0, count).Select(i => $"SKU-{i}").ToArray();

        ErrorOr<List<ProductAvailability>> result = await scope.ServiceProvider.GetRequiredService<GetAvailabilityQueryHandler>()
            .Handle(new GetAvailabilityQuery(skus), CancellationToken.None);

        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
    }

    [Fact]
    public async Task List_SearchesNameAndSkuIgnoringCaseAndTreatsWildcardsAsText()
    {
        await using WarehouseTestApp app = await _fixture.CreateAppAsync();
        IWarehouseStore store = app.Services.GetRequiredService<IWarehouseStore>();
        string marker = WarehouseTestHelpers.NewSku()[..8];
        await WarehouseTestHelpers.SeedProductAsync(store, $"{marker}-1", $"{marker} 100% wool", 4);
        await WarehouseTestHelpers.SeedProductAsync(store, $"{marker}-2", $"{marker} 100 percent");
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        ListStockQueryHandler handler = scope.ServiceProvider.GetRequiredService<ListStockQueryHandler>();

        ErrorOr<PagedResult<StockListItem>> byName = await handler.Handle(
            new ListStockQuery(1, 20, $"{marker.ToUpperInvariant()} 100%"), CancellationToken.None);
        ErrorOr<PagedResult<StockListItem>> byUnderscore = await handler.Handle(
            new ListStockQuery(1, 20, $"{marker}_1"), CancellationToken.None);

        StockListItem item = Assert.Single(byName.Value.Items);
        Assert.Equal(new StockListItem($"{marker}-1", $"{marker} 100% wool", 4, 0, 4), item);
        Assert.Empty(byUnderscore.Value.Items);
    }

    [Fact]
    public async Task ProductChanged_UpdatesTheCopyAndAnOlderVersionChangesNothing()
    {
        await using WarehouseTestApp app = await _fixture.CreateAppAsync();
        IWarehouseStore store = app.Services.GetRequiredService<IWarehouseStore>();
        string sku = await SeedAsync(store, 3);

        await app.Publisher.PublishAsync(new ProductChangedIntegrationEvent(sku, "New name", "Description.", 15m, 2));
        await app.Publisher.PublishAsync(new ProductChangedIntegrationEvent(sku, "Old name", "Description.", 10m, 1));
        await app.Publisher.PublishAsync(new ProductChangedIntegrationEvent(sku, "Newest name", "Description.", 20m, 3));

        await using IQuerySession session = store.QuerySession();
        Product? product = await Eventually.WaitForAsync(async () =>
            await session.LoadAsync<Product>(sku) is { CatalogVersion: 3 } changed ? changed : null);

        Assert.NotNull(product);
        Assert.Equal("Newest name", product.Name);
        Assert.Equal(20m, product.Price);
        Assert.Equal(3u, product.Quantity);
        Assert.Equal(4, (await session.Events.FetchStreamAsync(sku)).Count);
    }

    private static async Task<string> SeedAsync(IWarehouseStore store, uint quantity)
    {
        string sku = WarehouseTestHelpers.NewSku();
        await WarehouseTestHelpers.SeedProductAsync(store, sku, initialQuantity: quantity);

        return sku;
    }
}
