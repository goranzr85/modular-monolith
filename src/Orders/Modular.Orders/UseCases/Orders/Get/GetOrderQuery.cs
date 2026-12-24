using ErrorOr;
using Marten;
using Modular.Orders.Errors;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.UseCases.Orders.Get;

internal sealed record GetOrderQuery(Guid OrderId, Guid? CustomerId = null);

internal sealed class GetOrderQueryHandler
{
    private readonly IOrderStore _store;

    public GetOrderQueryHandler(IOrderStore store)
    {
        _store = store;
    }

    public async Task<ErrorOr<OrderView>> Handle(GetOrderQuery query, CancellationToken cancellationToken)
    {
        await using IQuerySession session = _store.QuerySession();
        OrderView? order = await session.LoadAsync<OrderView>(query.OrderId, cancellationToken);

        return order is null || (query.CustomerId is { } customerId && customerId != order.CustomerId)
            ? OrderErrors.NotFound(query.OrderId)
            : order;
    }
}
