using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Common;
using Modular.Payments.Errors;
using Modular.Payments.Gateway;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.FakeResult;

internal sealed record ReportFakeResultCommand(Guid OrderId, Guid CustomerId, bool Succeeded);

internal sealed class ReportFakeResultCommandHandler
{
    private readonly PaymentsDbContext _dbContext;
    private readonly GatewayResultRecorder _recorder;

    public ReportFakeResultCommandHandler(PaymentsDbContext dbContext, GatewayResultRecorder recorder)
    {
        _dbContext = dbContext;
        _recorder = recorder;
    }

    public async Task<ErrorOr<Unit>> Handle(ReportFakeResultCommand command, CancellationToken cancellationToken)
    {
        Payment? payment = await _dbContext.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.OrderId == command.OrderId && p.CustomerId == command.CustomerId, cancellationToken);

        if (payment is null)
        {
            return PaymentErrors.NotFound(command.OrderId);
        }

        if (payment.Status is not PaymentStatus.AwaitingPayment)
        {
            return PaymentErrors.NotAwaited(payment.Status);
        }

        if (payment.GatewayPaymentId is null)
        {
            return PaymentErrors.NotStarted();
        }

        GatewayOutcome outcome = command.Succeeded ? GatewayOutcome.PaymentSucceeded : GatewayOutcome.PaymentDeclined;
        await _recorder.RecordAsync(new GatewayResult(payment.GatewayPaymentId, outcome), cancellationToken);

        return Unit.Value;
    }
}
