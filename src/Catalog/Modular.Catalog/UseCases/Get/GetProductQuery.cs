using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Catalog.Errors;

namespace Modular.Catalog.UseCases.Get;

internal sealed record GetProductQuery(string Sku);

internal sealed record ProductDetails(string Sku, string Name, string Description, decimal Price, long Version, string? ImageUrl);

internal sealed class GetProductQueryHandler
{
    private readonly CatalogDbContext _catalogDbContext;

    public GetProductQueryHandler(CatalogDbContext catalogDbContext)
    {
        _catalogDbContext = catalogDbContext;
    }

    public async Task<ErrorOr<ProductDetails>> Handle(GetProductQuery query, CancellationToken cancellationToken)
    {
        Product? product = await _catalogDbContext.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Sku == query.Sku, cancellationToken);

        if (product is null)
        {
            return ProductErrors.ProductNotFound(query.Sku);
        }

        string? hash = await _catalogDbContext.ProductImages
            .Where(i => i.Sku == query.Sku)
            .Select(i => i.Hash)
            .FirstOrDefaultAsync(cancellationToken);

        return new ProductDetails(product.Sku, product.Name, product.Description, product.Price, product.Version,
            hash is null ? null : ProductImage.Url(product.Sku, hash));
    }
}
