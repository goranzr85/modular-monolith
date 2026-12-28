using ErrorOr;
using Marten;
using Modular.Common;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.UseCases.Orders.List;

internal sealed record ListOrdersQuery(int? Page, int? PageSize, string? Search = null, OrderState? State = null, Guid? CustomerId = null);

internal sealed record OrderListItem(Guid Id, string Number, OrderState State, CancellationReason? CancellationReason, string Recipient,
    decimal Total, DateTimeOffset PlacedAt, DateTimeOffset? PaymentDeadline);

internal sealed class ListOrdersQueryHandler
{
    private readonly IOrderStore _store;

    public ListOrdersQueryHandler(IOrderStore store)
    {
        _store = store;
    }

    public async Task<ErrorOr<PagedResult<OrderListItem>>> Handle(ListOrdersQuery query, CancellationToken cancellationToken)
    {
        ErrorOr<Paging> pagingResult = Paging.Create(query.Page, query.PageSize, query.Search);

        if (pagingResult.IsError)
        {
            return pagingResult.Errors;
        }

        Paging paging = pagingResult.Value;
        await using IQuerySession session = _store.QuerySession();
        IQueryable<OrderView> orders = session.Query<OrderView>();

        if (query.CustomerId is { } customerId)
        {
            orders = orders.Where(order => order.CustomerId == customerId);
        }

        if (query.State is { } state)
        {
            orders = orders.Where(order => order.State == state);
        }

        if (paging.Search is { } search)
        {
            orders = orders.Where(order => order.Number.Contains(search, StringComparison.OrdinalIgnoreCase)
                || order.Recipient.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        int totalCount = await orders.CountAsync(cancellationToken);

        IOrderedQueryable<OrderView> sorted = query.State is OrderState.Paid
            ? orders.OrderBy(order => order.PlacedAt)
            : orders.OrderByDescending(order => order.PlacedAt);

        IReadOnlyList<OrderView> page = await sorted
            .ThenBy(order => order.Id)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        List<OrderListItem> items = page
            .Select(order => new OrderListItem(order.Id, order.Number, order.State, order.CancellationReason, order.Recipient,
                order.Total, order.PlacedAt, order.PaymentDeadline))
            .ToList();

        return new PagedResult<OrderListItem>(items, paging.Page, paging.PageSize, totalCount);
    }
}
