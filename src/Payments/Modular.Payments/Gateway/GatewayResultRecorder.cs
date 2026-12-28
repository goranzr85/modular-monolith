using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Payments.Models;

namespace Modular.Payments.Gateway;

internal enum GatewayOutcome
{
    PaymentSucceeded,
    PaymentDeclined,
    RefundCompleted,
    RefundFailed
}

internal sealed record GatewayResult(string GatewayPaymentId, GatewayOutcome Outcome);

internal sealed class GatewayResultRecorder
{
    private readonly PaymentsDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GatewayResultRecorder> _logger;

    public GatewayResultRecorder(PaymentsDbContext dbContext, TimeProvider timeProvider, ILogger<GatewayResultRecorder> logger)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task RecordAsync(GatewayResult result, CancellationToken cancellationToken)
    {
        Payment? payment = await PaymentTransaction.RunAsync(_dbContext, () => ApplyAsync(result, cancellationToken), cancellationToken);

        if (payment is null)
        {
            _logger.LogWarning("The gateway reported {Outcome} for the unknown payment {GatewayPaymentId}; ignored.",
                result.Outcome, result.GatewayPaymentId);
            return;
        }

        using IDisposable? order = OrderTracing.BeginLogScope(_logger, payment.OrderId);

        _logger.LogInformation("The gateway reported {Outcome} for order {OrderId}: payment {Status}, refund {RefundStatus}.",
            result.Outcome, payment.OrderId, payment.Status, payment.RefundStatus);

        if (result.Outcome is GatewayOutcome.RefundFailed)
        {
            _logger.LogError("The refund of order {OrderId} failed and has to be settled by hand.", payment.OrderId);
        }
    }

    private async Task<Payment?> ApplyAsync(GatewayResult result, CancellationToken cancellationToken)
    {
        Payment? payment = await _dbContext.Payments
            .FirstOrDefaultAsync(p => p.GatewayPaymentId == result.GatewayPaymentId, cancellationToken);
        DateTimeOffset now = _timeProvider.GetUtcNow();

        if (payment is not null)
        {
            Activity.Current?.SetTag(OrderTracing.OrderIdKey, payment.OrderId.ToString());
        }

        switch (result.Outcome)
        {
            case GatewayOutcome.PaymentSucceeded:
                payment?.Pay(now);
                break;
            case GatewayOutcome.RefundCompleted:
                payment?.CompleteRefund(now);
                break;
            case GatewayOutcome.RefundFailed:
                payment?.FailRefund(now);
                break;
        }

        return payment;
    }
}
