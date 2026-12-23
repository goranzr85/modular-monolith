using ErrorOr;
using Marten;
using Modular.Warehouse.Errors;
using Modular.Warehouse.UseCases.Products.Models;

namespace Modular.Warehouse.UseCases.Stock.Get;

internal sealed record GetStockQuery(string Sku);

internal sealed record StockDetails(string Sku, string Name, uint OnHand, uint Reserved, uint Available);

internal sealed class GetStockQueryHandler
{
    private readonly IDocumentStore _documentStore;

    public GetStockQueryHandler(IDocumentStore documentStore)
    {
        _documentStore = documentStore;
    }

    public async Task<ErrorOr<StockDetails>> Handle(GetStockQuery query, CancellationToken cancellationToken)
    {
        await using IQuerySession session = _documentStore.QuerySession();
        Product? product = await session.LoadAsync<Product>(query.Sku, cancellationToken);

        if (product is null)
        {
            return ProductErrors.ProductNotFound(query.Sku);
        }

        return new StockDetails(product.Sku, product.Name, product.Quantity, 0, product.Quantity);
    }
}
