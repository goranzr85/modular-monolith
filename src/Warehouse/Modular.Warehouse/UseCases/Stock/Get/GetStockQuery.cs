using ErrorOr;
using Marten;
using Modular.Warehouse.Errors;
using Modular.Warehouse.UseCases.Products.Models;

namespace Modular.Warehouse.UseCases.Stock.Get;

internal sealed record GetStockQuery(string Sku);

internal sealed record StockDetails(string Sku, string Name, uint OnHand, uint Reserved, uint Available,
    StockReservation[] Reservations);

internal sealed record StockReservation(Guid OrderId, uint Quantity);

internal sealed class GetStockQueryHandler
{
    private readonly IWarehouseStore _documentStore;

    public GetStockQueryHandler(IWarehouseStore documentStore)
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

        StockReservation[] reservations = product.Reservations
            .OrderBy(reservation => reservation.Key)
            .Select(reservation => new StockReservation(reservation.Key, reservation.Value))
            .ToArray();

        return new StockDetails(product.Sku, product.Name, product.Quantity, product.Reserved, product.Available, reservations);
    }
}
