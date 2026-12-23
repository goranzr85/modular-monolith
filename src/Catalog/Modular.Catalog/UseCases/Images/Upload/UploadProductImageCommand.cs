using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Catalog.Errors;
using Modular.Common;

namespace Modular.Catalog.UseCases.Images.Upload;

internal sealed record UploadProductImageCommand(string Sku, byte[] Content);

internal sealed class UploadProductImageCommandHandler
{
    private readonly CatalogDbContext _catalogDbContext;

    public UploadProductImageCommandHandler(CatalogDbContext catalogDbContext)
    {
        _catalogDbContext = catalogDbContext;
    }

    public async Task<ErrorOr<Unit>> Handle(UploadProductImageCommand command, CancellationToken cancellationToken)
    {
        ErrorOr<ProductImage> imageResult = ProductImage.Create(command.Sku, command.Content);

        if (imageResult.IsError)
        {
            return imageResult.Errors;
        }

        if (!await _catalogDbContext.Products.AnyAsync(p => p.Sku == command.Sku, cancellationToken))
        {
            return ProductErrors.ProductNotFound(command.Sku);
        }

        ProductImage? existing = await _catalogDbContext.ProductImages
            .FirstOrDefaultAsync(i => i.Sku == command.Sku, cancellationToken);

        if (existing is null)
        {
            _catalogDbContext.ProductImages.Add(imageResult.Value);
        }
        else
        {
            existing.ReplaceWith(imageResult.Value);
        }

        await _catalogDbContext.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
