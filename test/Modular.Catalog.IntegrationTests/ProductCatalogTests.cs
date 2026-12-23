using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Catalog.Seeding;
using Modular.Catalog.UseCases.Change;
using Modular.Catalog.UseCases.Create;
using Modular.Catalog.UseCases.Get;
using Modular.Catalog.UseCases.Images.Get;
using Modular.Catalog.UseCases.Images.Upload;
using Modular.Catalog.UseCases.List;
using Modular.Common;
using Xunit;

namespace Modular.Catalog.IntegrationTests;

[Collection(nameof(CatalogDatabaseCollection))]
public sealed class ProductCatalogTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01];

    private readonly CatalogDatabaseFixture _fixture;

    public ProductCatalogTests(CatalogDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    private static string NewSku() => Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    private async Task<T> RunAsync<THandler, T>(Func<THandler, Task<T>> action) where THandler : notnull
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();

        return await action(scope.ServiceProvider.GetRequiredService<THandler>());
    }

    private Task<ErrorOr<Unit>> CreateAsync(string sku, string name = "Test Product", decimal price = 9.99m) =>
        RunAsync<CreateProductCommandHandler, ErrorOr<Unit>>(h =>
            h.Handle(new CreateProductCommand(sku, name, "Description.", price), CancellationToken.None));

    private Task<ErrorOr<PagedResult<ProductListItem>>> ListAsync(int? page, int? pageSize, string? search) =>
        RunAsync<ListProductsQueryHandler, ErrorOr<PagedResult<ProductListItem>>>(h =>
            h.Handle(new ListProductsQuery(page, pageSize, search), CancellationToken.None));

    [Theory]
    [InlineData("lowercase")]
    [InlineData("WITH SPACE")]
    [InlineData("SIXTEEN-CHARS-XX")]
    [InlineData("TRAILING\n")]
    public async Task Create_WithAnInvalidSku_IsRefused(string sku)
    {
        ErrorOr<Unit> result = await CreateAsync(sku);

        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.001")]
    public async Task Create_WithAnInvalidPrice_IsRefused(string price)
    {
        ErrorOr<Unit> result = await CreateAsync(NewSku(), price: decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
    }

    [Fact]
    public async Task Change_WithAnOldVersion_ReturnsConflictAndChangesNothing()
    {
        string sku = NewSku();
        await CreateAsync(sku);
        ChangeProductCommand first = new(sku, "First", "Description.", 10m, 1);
        ChangeProductCommand second = new(sku, "Second", "Description.", 11m, 1);

        ErrorOr<Unit> firstResult = await RunAsync<ChangeProductCommandHandler, ErrorOr<Unit>>(h => h.Handle(first, CancellationToken.None));
        ErrorOr<Unit> secondResult = await RunAsync<ChangeProductCommandHandler, ErrorOr<Unit>>(h => h.Handle(second, CancellationToken.None));
        ErrorOr<ProductDetails> product = await RunAsync<GetProductQueryHandler, ErrorOr<ProductDetails>>(h =>
            h.Handle(new GetProductQuery(sku), CancellationToken.None));

        Assert.False(firstResult.IsError);
        Assert.Equal(ErrorType.Conflict, secondResult.FirstError.Type);
        Assert.Equal("First", product.Value.Name);
        Assert.Equal(2, product.Value.Version);
    }

    [Fact]
    public async Task Change_WritesAnOutboxMessageWithTheNewVersion()
    {
        string sku = NewSku();
        await CreateAsync(sku);

        await RunAsync<ChangeProductCommandHandler, ErrorOr<Unit>>(h =>
            h.Handle(new ChangeProductCommand(sku, "Renamed", "Description.", 12.50m, 1), CancellationToken.None));

        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();
        OutboxMessage message = await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().OutboxMessages
            .SingleAsync(m => m.Type == "ProductChangedEvent" && m.Content.Contains(sku));

        Assert.Contains("Renamed", message.Content);
        Assert.Contains("\"Version\":2", message.Content);
    }

    [Fact]
    public async Task List_SearchesNameAndSkuIgnoringCaseAndTreatsWildcardsAsText()
    {
        string marker = NewSku()[..8];
        await CreateAsync($"{marker}-1", $"{marker} 100% wool");
        await CreateAsync($"{marker}-2", $"{marker} 100 percent");

        ErrorOr<PagedResult<ProductListItem>> byName = await ListAsync(1, 20, $"{marker.ToLowerInvariant()} 100%");
        ErrorOr<PagedResult<ProductListItem>> bySku = await ListAsync(1, 20, $"{marker.ToLowerInvariant()}-2");
        ErrorOr<PagedResult<ProductListItem>> byUnderscore = await ListAsync(1, 20, $"{marker}_1");

        Assert.Equal($"{marker}-1", Assert.Single(byName.Value.Items).Sku);
        Assert.Equal($"{marker}-2", Assert.Single(bySku.Value.Items).Sku);
        Assert.Empty(byUnderscore.Value.Items);
    }

    [Fact]
    public async Task List_ReturnsPagesWithTheTotalAndAnEmptyPagePastTheEnd()
    {
        string marker = NewSku()[..8];
        await CreateAsync($"{marker}-B", $"{marker} b");
        await CreateAsync($"{marker}-A", $"{marker} a");

        ErrorOr<PagedResult<ProductListItem>> second = await ListAsync(2, 1, marker);
        ErrorOr<PagedResult<ProductListItem>> pastTheEnd = await ListAsync(int.MaxValue, 100, marker);

        Assert.Equal($"{marker}-B", Assert.Single(second.Value.Items).Sku);
        Assert.Equal(2, second.Value.TotalCount);
        Assert.Empty(pastTheEnd.Value.Items);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task List_WithPagingOutOfRange_IsRefused(int page, int pageSize)
    {
        ErrorOr<PagedResult<ProductListItem>> result = await ListAsync(page, pageSize, null);

        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
    }

    [Fact]
    public async Task Image_IsRecognizedByContentAndItsAddressFollowsTheContent()
    {
        string sku = NewSku();
        await CreateAsync(sku);

        ErrorOr<Unit> text = await UploadAsync(sku, "not an image"u8.ToArray());
        ErrorOr<Unit> tooLarge = await UploadAsync(sku, [.. Png, .. new byte[1024 * 1024]]);
        await UploadAsync(sku, Png);
        string? first = (await ListAsync(1, 1, sku)).Value.Items[0].ImageUrl;
        await UploadAsync(sku, [.. Png, 0x02]);
        string? second = (await ListAsync(1, 1, sku)).Value.Items[0].ImageUrl;
        ErrorOr<ProductImage> image = await RunAsync<GetProductImageQueryHandler, ErrorOr<ProductImage>>(h =>
            h.Handle(new GetProductImageQuery(sku), CancellationToken.None));

        Assert.Equal("Product.NotAnImage", text.FirstError.Code);
        Assert.Equal("Product.ImageTooLarge", tooLarge.FirstError.Code);
        Assert.NotNull(first);
        Assert.NotEqual(first, second);
        Assert.Equal("image/png", image.Value.ContentType);
    }

    [Fact]
    public async Task Seed_FillsOnlyAnEmptyModule()
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();
        CatalogDbContext dbContext = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        await CreateAsync(NewSku());
        int before = await dbContext.Products.CountAsync();

        await _fixture.Services.SeedCatalogAsync();

        Assert.Equal(before, await dbContext.Products.CountAsync());
    }

    private Task<ErrorOr<Unit>> UploadAsync(string sku, byte[] content) =>
        RunAsync<UploadProductImageCommandHandler, ErrorOr<Unit>>(h =>
            h.Handle(new UploadProductImageCommand(sku, content), CancellationToken.None));
}
