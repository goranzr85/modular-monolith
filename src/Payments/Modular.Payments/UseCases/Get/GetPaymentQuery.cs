using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Payments.Errors;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.Get;

internal sealed record GetPaymentQuery(Guid OrderId, Guid? CustomerId = null);

internal sealed record PaymentDetails(Guid Id, Guid OrderId, decimal Amount, PaymentStatus Status, DateTimeOffset? PaidAt,
    RefundStatus? RefundStatus, DateTimeOffset? RefundCompletedAt, DateTimeOffset? RefundFailedAt)
{
    public string? StripePublishableKey { get; init; }
}

internal sealed class GetPaymentQueryHandler
{
    private readonly PaymentsDbContext _dbContext;

    public GetPaymentQueryHandler(PaymentsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<ErrorOr<PaymentDetails>> Handle(GetPaymentQuery query, CancellationToken cancellationToken)
    {
        PaymentDetails? payment = await _dbContext.Payments
            .AsNoTracking()
            .Where(p => p.OrderId == query.OrderId && (query.CustomerId == null || p.CustomerId == query.CustomerId))
            .Select(p => new PaymentDetails(p.Id, p.OrderId, p.Amount, p.Status, p.PaidAt, p.RefundStatus, p.RefundCompletedAt, p.RefundFailedAt))
            .FirstOrDefaultAsync(cancellationToken);

        return payment is null ? PaymentErrors.NotFound(query.OrderId) : payment;
    }
}
