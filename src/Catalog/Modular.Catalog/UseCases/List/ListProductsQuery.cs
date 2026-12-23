using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Common;

namespace Modular.Catalog.UseCases.List;

internal sealed record ListProductsQuery(int? Page, int? PageSize, string? Search);

internal sealed record ProductListItem(string Sku, string Name, decimal Price, string? ImageUrl);

internal sealed class ListProductsQueryHandler
{
    private const string EscapeCharacter = "\\";

    private readonly CatalogDbContext _catalogDbContext;

    public ListProductsQueryHandler(CatalogDbContext catalogDbContext)
    {
        _catalogDbContext = catalogDbContext;
    }

    public async Task<ErrorOr<PagedResult<ProductListItem>>> Handle(ListProductsQuery query, CancellationToken cancellationToken)
    {
        ErrorOr<Paging> pagingResult = Paging.Create(query.Page, query.PageSize, query.Search);

        if (pagingResult.IsError)
        {
            return pagingResult.Errors;
        }

        Paging paging = pagingResult.Value;
        IQueryable<Product> products = _catalogDbContext.Products.AsNoTracking();

        if (paging.Search is not null)
        {
            string pattern = $"%{Escape(paging.Search)}%";

            products = products.Where(p => EF.Functions.ILike(p.Name, pattern, EscapeCharacter)
                || EF.Functions.ILike(p.Sku, pattern, EscapeCharacter));
        }

        int totalCount = await products.CountAsync(cancellationToken);

        var page = await products
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Sku)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .Select(p => new
            {
                p.Sku,
                p.Name,
                p.Price,
                Hash = _catalogDbContext.ProductImages.Where(i => i.Sku == p.Sku).Select(i => i.Hash).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        List<ProductListItem> items = page
            .Select(p => new ProductListItem(p.Sku, p.Name, p.Price, p.Hash is null ? null : ProductImage.Url(p.Sku, p.Hash)))
            .ToList();

        return new PagedResult<ProductListItem>(items, paging.Page, paging.PageSize, totalCount);
    }

    private static string Escape(string search) => search
        .Replace(EscapeCharacter, @"\\", StringComparison.Ordinal)
        .Replace("%", @"\%", StringComparison.Ordinal)
        .Replace("_", @"\_", StringComparison.Ordinal);
}
