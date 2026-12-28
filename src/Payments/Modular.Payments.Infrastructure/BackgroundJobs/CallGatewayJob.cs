using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Payments.Gateway;
using Modular.Payments.Models;
using Quartz;

namespace Modular.Payments.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
internal sealed class CallGatewayJob : IJob
{
    private const int BatchSize = 20;

    private readonly PaymentsDbContext _dbContext;
    private readonly IPaymentGateway _gateway;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CallGatewayJob> _logger;

    public CallGatewayJob(PaymentsDbContext dbContext, IPaymentGateway gateway, TimeProvider timeProvider, ILogger<CallGatewayJob> logger)
    {
        _dbContext = dbContext;
        _gateway = gateway;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task Execute(IJobExecutionContext context) => CallAsync(context.CancellationToken);

    internal async Task CallAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();

        var due = await _dbContext.Payments
            .AsNoTracking()
            .Where(p => p.NextCall != GatewayCall.None && p.NextCallAt <= now)
            .OrderBy(p => p.NextCallAt)
            .ThenBy(p => p.Id)
            .Take(BatchSize)
            .Select(p => new { p.Id, p.OrderId })
            .ToListAsync(cancellationToken);

        foreach (var payment in due)
        {
            using IDisposable step = OrderTracing.Start(_logger, "payment gateway call", payment.OrderId);

            try
            {
                await CallAsync(payment.Id, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Calling the gateway for payment {PaymentId} failed; it is tried again later.", payment.Id);
                await PostponeAsync(payment.Id, cancellationToken);
            }
        }
    }

    private async Task CallAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        _dbContext.ChangeTracker.Clear();
        Payment payment = await _dbContext.Payments.SingleAsync(p => p.Id == paymentId, cancellationToken);

        switch (payment.NextCall)
        {
            case GatewayCall.CancelPayment:
                CancellationAnswer answer = await _gateway.CancelPaymentAsync(payment.GatewayPaymentId!, cancellationToken);

                if (answer is CancellationAnswer.AlreadyPaid)
                {
                    payment.Pay(_timeProvider.GetUtcNow());
                }
                else
                {
                    payment.AcceptCancellation();
                }

                break;

            case GatewayCall.Refund:
                payment.AcceptRefund(await _gateway.RefundAsync(payment.OrderId, payment.GatewayPaymentId!, cancellationToken));
                break;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private Task PostponeAsync(Guid paymentId, CancellationToken cancellationToken) => PaymentTransaction.RunAsync(_dbContext, async () =>
    {
        Payment payment = await _dbContext.Payments.SingleAsync(p => p.Id == paymentId, cancellationToken);
        payment.PostponeCall(_timeProvider.GetUtcNow());

        return payment;
    }, cancellationToken);
}
