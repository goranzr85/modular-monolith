using ErrorOr;
using Modular.Common;
using Modular.Payments.Gateway;
using Modular.Payments.Models;
using Modular.Payments.UseCases.List;
using Xunit;

namespace Modular.Payments.IntegrationTests;

[Collection(nameof(PaymentsCollection))]
public sealed class CancelingTests : IDisposable
{
    private readonly PaymentsFixture _payments;

    public CancelingTests(PaymentsFixture payments)
    {
        _payments = payments;
    }

    public void Dispose()
    {
        _payments.Gateway.IsUnavailable = false;
        _payments.Gateway.IsPaidAtTheGateway = false;
        _payments.Gateway.WhileCreating = null;
    }

    [Fact]
    public async Task ACanceledUnpaidOrder_IsCanceledAtTheGatewayOnce_AndCannotBePaid()
    {
        (Guid orderId, Guid customerId) = await _payments.StartedPaymentAsync();

        await _payments.CancelAsync(orderId, customerId);
        await _payments.CancelAsync(orderId, customerId);
        await _payments.CallGatewayAsync();
        await _payments.CallGatewayAsync();

        Assert.Equal(["cancel"], await CallsAsync(orderId));
        Assert.Equal(ErrorType.Conflict, (await _payments.ClientSecretAsync(orderId, customerId)).FirstError.Type);
        Assert.Equal(ErrorType.Conflict, (await _payments.FakeResultAsync(orderId, customerId, true)).FirstError.Type);
        Payment payment = await _payments.FindAsync(orderId);
        Assert.Equal((PaymentStatus.Canceled, null), (payment.Status, payment.RefundStatus));
    }

    [Fact]
    public async Task ACancellationBeforeTheRequest_IsRemembered()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();

        await _payments.CancelAsync(orderId, customerId);
        await _payments.RequestAsync(orderId, customerId);

        Assert.Equal(PaymentStatus.Canceled, (await _payments.FindAsync(orderId)).Status);
        Assert.Equal(ErrorType.Conflict, (await _payments.ClientSecretAsync(orderId, customerId)).FirstError.Type);
    }

    [Fact]
    public async Task ACanceledPaidOrder_IsRefundedOnce_AlsoWhenTheMessageArrivesTwice()
    {
        (Guid orderId, Guid customerId) = await _payments.PaidPaymentAsync();

        await _payments.CancelAsync(orderId, customerId);
        await _payments.CancelAsync(orderId, customerId);
        RefundStatus? requested = (await _payments.FindAsync(orderId)).RefundStatus;
        await _payments.CallGatewayAsync();
        RefundStatus? accepted = (await _payments.FindAsync(orderId)).RefundStatus;
        await _payments.ReportFakeRefundsAsync();
        await _payments.CancelAsync(orderId, customerId);
        await _payments.CallGatewayAsync();

        Payment payment = await _payments.FindAsync(orderId);
        Assert.Equal((RefundStatus.Pending, RefundStatus.Pending), (requested, accepted));
        Assert.Equal((PaymentStatus.Paid, RefundStatus.Completed), (payment.Status, payment.RefundStatus));
        Assert.NotNull(payment.RefundCompletedAt);
        Assert.Equal(["refund"], await CallsAsync(orderId));
    }

    [Fact]
    public async Task APaymentAfterTheCancellation_IsRefunded_AndNotAnnounced()
    {
        (Guid orderId, Guid customerId) = await _payments.StartedPaymentAsync();

        await _payments.CancelAsync(orderId, customerId);
        await _payments.ReportAsync(orderId, GatewayOutcome.PaymentSucceeded);
        await _payments.CallGatewayAsync();

        Payment payment = await _payments.FindAsync(orderId);
        Assert.Equal((PaymentStatus.Paid, RefundStatus.Pending), (payment.Status, payment.RefundStatus));
        Assert.Equal(["refund"], await CallsAsync(orderId));
        Assert.Empty(await _payments.OutboxAsync(orderId));
    }

    [Fact]
    public async Task WhenTheGatewaySaysItWasAlreadyPaid_ThePaymentIsRefunded()
    {
        (Guid orderId, Guid customerId) = await _payments.StartedPaymentAsync();
        _payments.Gateway.IsPaidAtTheGateway = true;

        await _payments.CancelAsync(orderId, customerId);
        await _payments.CallGatewayAsync();
        await _payments.CallGatewayAsync();

        Payment payment = await _payments.FindAsync(orderId);
        Assert.Equal((PaymentStatus.Paid, RefundStatus.Pending), (payment.Status, payment.RefundStatus));
        Assert.Equal(["cancel", "refund"], await CallsAsync(orderId));
    }

    [Fact]
    public async Task ACancellationWhileThePaymentIsBeingCreated_CancelsItAtTheGateway()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();
        await _payments.RequestAsync(orderId, customerId);
        _payments.Gateway.WhileCreating = () => _payments.CancelAsync(orderId, customerId);

        ErrorOr<string> clientSecret = await _payments.ClientSecretAsync(orderId, customerId);
        await _payments.CallGatewayAsync();

        Assert.Equal(ErrorType.Conflict, clientSecret.FirstError.Type);
        Assert.Equal(["cancel"], await CallsAsync(orderId));
    }

    [Fact]
    public async Task WithTheGatewayUnavailable_TheRefundWaitsWithGrowingPauses_AndIsDoneLater()
    {
        (Guid orderId, Guid customerId) = await _payments.PaidPaymentAsync();
        _payments.Gateway.IsUnavailable = true;

        await _payments.CancelAsync(orderId, customerId);
        await _payments.CallGatewayAsync();
        await _payments.CallGatewayAsync();
        int callsWithoutAPause = (await CallsAsync(orderId)).Length;
        _payments.Clock.Advance(TimeSpan.FromSeconds(3));
        await _payments.CallGatewayAsync();
        Payment waiting = await _payments.FindAsync(orderId);
        _payments.Gateway.IsUnavailable = false;
        _payments.Clock.Advance(TimeSpan.FromMinutes(5));
        await _payments.CallGatewayAsync();
        await _payments.ReportFakeRefundsAsync();

        Assert.Equal(1, callsWithoutAPause);
        Assert.Equal((RefundStatus.Pending, GatewayCall.Refund, 2), (waiting.RefundStatus, waiting.NextCall, waiting.FailedCalls));
        Assert.Equal(["refund", "refund", "refund"], await CallsAsync(orderId));
        Assert.Equal(RefundStatus.Completed, (await _payments.FindAsync(orderId)).RefundStatus);
    }

    [Fact]
    public async Task ARefundThatFailsAfterItWasCompleted_IsListedAsFailed_AndStaysFailed()
    {
        (Guid orderId, Guid customerId) = await _payments.PaidPaymentAsync();
        await _payments.CancelAsync(orderId, customerId);
        await _payments.CallGatewayAsync();
        await _payments.ReportAsync(orderId, GatewayOutcome.RefundCompleted);
        bool isListedBefore = await IsListedAsFailedAsync(orderId);

        await _payments.ReportAsync(orderId, GatewayOutcome.RefundFailed);
        await _payments.ReportAsync(orderId, GatewayOutcome.RefundCompleted);

        Payment payment = await _payments.FindAsync(orderId);
        Assert.False(isListedBefore);
        Assert.Equal(RefundStatus.Failed, payment.RefundStatus);
        Assert.NotNull(payment.RefundFailedAt);
        Assert.True(await IsListedAsFailedAsync(orderId));
    }

    [Fact]
    public async Task APaymentAndACancellationAtTheSameTime_NeverKeepTheMoneyOfACanceledOrder()
    {
        for (int round = 0; round < 10; round++)
        {
            (Guid orderId, Guid customerId) = await _payments.StartedPaymentAsync();

            await Task.WhenAll(_payments.FakeResultAsync(orderId, customerId, true), _payments.CancelAsync(orderId, customerId));

            Payment payment = await _payments.FindAsync(orderId);
            Assert.NotNull(payment.CanceledAt);
            Assert.Equal(payment.Status is PaymentStatus.Paid, payment.RefundStatus is RefundStatus.Pending);
        }
    }

    [Fact]
    public async Task ARequestAndACancellationAtTheSameTime_LeaveOneCanceledPayment()
    {
        for (int round = 0; round < 10; round++)
        {
            Guid orderId = Guid.NewGuid();
            Guid customerId = Guid.NewGuid();

            await Task.WhenAll(_payments.RequestAsync(orderId, customerId), _payments.CancelAsync(orderId, customerId));

            Assert.Equal(PaymentStatus.Canceled, (await _payments.FindAsync(orderId)).Status);
        }
    }

    private async Task<string[]> CallsAsync(Guid orderId)
    {
        string? gatewayPaymentId = (await _payments.FindAsync(orderId)).GatewayPaymentId;

        return _payments.Gateway.Calls.Where(call => call.GatewayPaymentId == gatewayPaymentId).Select(call => call.Call).ToArray();
    }

    private async Task<bool> IsListedAsFailedAsync(Guid orderId)
    {
        ErrorOr<PagedResult<PaymentListItem>> failed = await _payments.RunAsync<ListPaymentsQueryHandler, ErrorOr<PagedResult<PaymentListItem>>>(
            handler => handler.Handle(new ListPaymentsQuery(1, 100, RefundStatus.Failed), CancellationToken.None));

        return failed.Value.Items.Any(item => item.OrderId == orderId);
    }
}
