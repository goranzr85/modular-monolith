using Microsoft.EntityFrameworkCore;
using Modular.Payments.Gateway;
using Modular.Payments.Models;
using Quartz;

namespace Modular.Payments.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
internal sealed class ReportFakeRefundsJob : IJob
{
    private readonly PaymentsDbContext _dbContext;
    private readonly GatewayResultRecorder _recorder;

    public ReportFakeRefundsJob(PaymentsDbContext dbContext, GatewayResultRecorder recorder)
    {
        _dbContext = dbContext;
        _recorder = recorder;
    }

    public Task Execute(IJobExecutionContext context) => ReportAsync(context.CancellationToken);

    internal async Task ReportAsync(CancellationToken cancellationToken)
    {
        List<string> refunded = await _dbContext.Payments
            .AsNoTracking()
            .Where(p => p.RefundStatus == RefundStatus.Pending && p.GatewayRefundId != null)
            .Select(p => p.GatewayPaymentId!)
            .ToListAsync(cancellationToken);

        foreach (string gatewayPaymentId in refunded)
        {
            await _recorder.RecordAsync(new GatewayResult(gatewayPaymentId, GatewayOutcome.RefundCompleted), cancellationToken);
        }
    }
}
