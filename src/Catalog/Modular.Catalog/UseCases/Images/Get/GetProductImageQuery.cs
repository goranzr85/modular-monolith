using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Catalog.Errors;

namespace Modular.Catalog.UseCases.Images.Get;

internal sealed record GetProductImageQuery(string Sku);

internal sealed class GetProductImageQueryHandler
{
    private readonly CatalogDbContext _catalogDbContext;

    public GetProductImageQueryHandler(CatalogDbContext catalogDbContext)
    {
        _catalogDbContext = catalogDbContext;
    }

    public async Task<ErrorOr<ProductImage>> Handle(GetProductImageQuery query, CancellationToken cancellationToken)
    {
        ProductImage? image = await _catalogDbContext.ProductImages
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Sku == query.Sku, cancellationToken);

        if (image is null)
        {
            return ProductErrors.ImageNotFound(query.Sku);
        }

        return image;
    }
}
