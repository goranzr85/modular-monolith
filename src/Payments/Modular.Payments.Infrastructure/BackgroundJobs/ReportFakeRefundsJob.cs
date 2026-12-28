using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Payments.Gateway;
using Modular.Payments.Models;
using Quartz;

namespace Modular.Payments.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
internal sealed class ReportFakeRefundsJob : IJob
{
    private readonly PaymentsDbContext _dbContext;
    private readonly GatewayResultRecorder _recorder;
    private readonly ILogger<ReportFakeRefundsJob> _logger;

    public ReportFakeRefundsJob(PaymentsDbContext dbContext, GatewayResultRecorder recorder, ILogger<ReportFakeRefundsJob> logger)
    {
        _dbContext = dbContext;
        _recorder = recorder;
        _logger = logger;
    }

    public Task Execute(IJobExecutionContext context) => ReportAsync(context.CancellationToken);

    internal async Task ReportAsync(CancellationToken cancellationToken)
    {
        var refunded = await _dbContext.Payments
            .AsNoTracking()
            .Where(p => p.RefundStatus == RefundStatus.Pending && p.GatewayRefundId != null)
            .Select(p => new { p.OrderId, GatewayPaymentId = p.GatewayPaymentId! })
            .ToListAsync(cancellationToken);

        foreach (var payment in refunded)
        {
            using IDisposable step = OrderTracing.Start(_logger, "payment refund report", payment.OrderId);
            await _recorder.RecordAsync(new GatewayResult(payment.GatewayPaymentId, GatewayOutcome.RefundCompleted), cancellationToken);
        }
    }
}
