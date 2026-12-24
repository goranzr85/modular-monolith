using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Common;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.List;

internal sealed record ListPaymentsQuery(int? Page, int? PageSize, RefundStatus? RefundStatus = null);

internal sealed record PaymentListItem(Guid Id, Guid OrderId, decimal Amount, PaymentStatus Status, DateTimeOffset? PaidAt,
    RefundStatus? RefundStatus, DateTimeOffset? RefundFailedAt);

internal sealed class ListPaymentsQueryHandler
{
    private readonly PaymentsDbContext _dbContext;

    public ListPaymentsQueryHandler(PaymentsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ErrorOr<PagedResult<PaymentListItem>>> Handle(ListPaymentsQuery query, CancellationToken cancellationToken)
    {
        ErrorOr<Paging> pagingResult = Paging.Create(query.Page, query.PageSize, null);

        if (pagingResult.IsError)
        {
            return pagingResult.Errors;
        }

        Paging paging = pagingResult.Value;
        IQueryable<Payment> payments = _dbContext.Payments.AsNoTracking();

        if (query.RefundStatus is { } refundStatus)
        {
            payments = payments.Where(p => p.RefundStatus == refundStatus);
        }

        int totalCount = await payments.CountAsync(cancellationToken);

        List<PaymentListItem> items = await payments
            .OrderByDescending(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .Select(p => new PaymentListItem(p.Id, p.OrderId, p.Amount, p.Status, p.PaidAt, p.RefundStatus, p.RefundFailedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<PaymentListItem>(items, paging.Page, paging.PageSize, totalCount);
    }
}
