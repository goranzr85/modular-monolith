using ErrorOr;
using Marten;
using Modular.Warehouse.UseCases.Products.Models;

namespace Modular.Warehouse.UseCases.Stock.Availability;

internal sealed record GetAvailabilityQuery(string[] Skus);

internal sealed record ProductAvailability(string Sku, StockLabel Label);

internal sealed class GetAvailabilityQueryHandler
{
    private const int MaxSkus = 100;

    private readonly IWarehouseStore _documentStore;

    public GetAvailabilityQueryHandler(IWarehouseStore documentStore)
    {
        _documentStore = documentStore;
    }

    public async Task<ErrorOr<List<ProductAvailability>>> Handle(GetAvailabilityQuery query, CancellationToken cancellationToken)
    {
        if (query.Skus.Length is 0 or > MaxSkus)
        {
            return Error.Validation("Availability.Skus", $"Ask for 1 to {MaxSkus} SKUs.");
        }

        string[] skus = query.Skus.Distinct(StringComparer.Ordinal).ToArray();

        await using IQuerySession session = _documentStore.QuerySession();
        IReadOnlyList<Product> products = await session.LoadManyAsync<Product>(cancellationToken, skus);
        Dictionary<string, Product> bySku = products.ToDictionary(p => p.Sku, StringComparer.Ordinal);

        return skus
            .Select(sku => new ProductAvailability(sku, bySku.TryGetValue(sku, out Product? product) && !product.IsDelisted
                ? StockLabels.For(product.Available)
                : StockLabel.OutOfStock))
            .ToList();
    }
}
