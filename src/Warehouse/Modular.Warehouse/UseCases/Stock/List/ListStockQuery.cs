using ErrorOr;
using Marten;
using Modular.Common;
using Modular.Warehouse.UseCases.Products.Models;

namespace Modular.Warehouse.UseCases.Stock.List;

internal sealed record ListStockQuery(int? Page, int? PageSize, string? Search);

internal sealed record StockListItem(string Sku, string Name, uint OnHand, uint Reserved, uint Available);

internal sealed class ListStockQueryHandler
{
    private readonly IWarehouseStore _documentStore;

    public ListStockQueryHandler(IWarehouseStore documentStore)
    {
        _documentStore = documentStore;
    }

    public async Task<ErrorOr<PagedResult<StockListItem>>> Handle(ListStockQuery query, CancellationToken cancellationToken)
    {
        ErrorOr<Paging> pagingResult = Paging.Create(query.Page, query.PageSize, query.Search);

        if (pagingResult.IsError)
        {
            return pagingResult.Errors;
        }

        Paging paging = pagingResult.Value;
        await using IQuerySession session = _documentStore.QuerySession();
        IQueryable<Product> products = session.Query<Product>();

        if (paging.Search is not null)
        {
            string search = paging.Search;

            products = products.Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || p.Sku.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        int totalCount = await products.CountAsync(cancellationToken);

        IReadOnlyList<Product> page = await products
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Sku)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        List<StockListItem> items = page
            .Select(p => new StockListItem(p.Sku, p.Name, p.Quantity, p.Reserved, p.Available))
            .ToList();

        return new PagedResult<StockListItem>(items, paging.Page, paging.PageSize, totalCount);
    }
}
