using ErrorOr;
using Modular.Common;
using Modular.Payments.Gateway;
using Modular.Payments.Models;
using Xunit;

namespace Modular.Payments.IntegrationTests;

[Collection(nameof(PaymentsCollection))]
public sealed class PayingTests
{
    private readonly PaymentsFixture _payments;

    public PayingTests(PaymentsFixture payments)
    {
        _payments = payments;
    }

    [Fact]
    public async Task ARepeatedRequest_LeavesOnePaymentWithTheFirstAmount()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();

        await _payments.RequestAsync(orderId, customerId, 20m);
        await _payments.RequestAsync(orderId, customerId, 99m);

        Payment payment = await _payments.FindAsync(orderId);
        Assert.Equal((PaymentStatus.AwaitingPayment, 20m, customerId), (payment.Status, payment.Amount, payment.CustomerId));
        Assert.Null(payment.GatewayPaymentId);
    }

    [Fact]
    public async Task TheClientSecret_StaysTheSame_AndGoesOnlyToTheCustomer()
    {
        (Guid orderId, Guid customerId) = await _payments.StartedPaymentAsync();

        ErrorOr<string> first = await _payments.ClientSecretAsync(orderId, customerId);
        ErrorOr<string> second = await _payments.ClientSecretAsync(orderId, customerId);
        ErrorOr<string> foreign = await _payments.ClientSecretAsync(orderId, Guid.NewGuid());
        ErrorOr<string> unknown = await _payments.ClientSecretAsync(Guid.NewGuid(), customerId);

        Assert.Equal(first.Value, second.Value);
        Assert.Equal(ErrorType.NotFound, foreign.FirstError.Type);
        Assert.Equal(ErrorType.NotFound, unknown.FirstError.Type);
    }

    [Fact]
    public async Task ADeclinedPayment_CanSucceedOnTheSecondAttempt()
    {
        (Guid orderId, Guid customerId) = await _payments.StartedPaymentAsync();

        ErrorOr<Unit> declined = await _payments.FakeResultAsync(orderId, customerId, false);
        Payment afterDecline = await _payments.FindAsync(orderId);
        ErrorOr<Unit> paid = await _payments.FakeResultAsync(orderId, customerId, true);
        Payment afterPayment = await _payments.FindAsync(orderId);

        Assert.False(declined.IsError);
        Assert.Equal(PaymentStatus.AwaitingPayment, afterDecline.Status);
        Assert.False(paid.IsError);
        Assert.Equal(PaymentStatus.Paid, afterPayment.Status);
        Assert.NotNull(afterPayment.PaidAt);
    }

    [Fact]
    public async Task ASuccessReportedTwice_IsPublishedOnce_WithTheOutboxIdAsMessageId()
    {
        var receive = await _payments.ListenAsync();
        (Guid orderId, _) = await _payments.PaidPaymentAsync();
        await _payments.ReportAsync(orderId, GatewayOutcome.PaymentSucceeded);

        await _payments.ProcessOutboxAsync();
        await _payments.ProcessOutboxAsync();

        var published = Assert.Single(await receive(), received => received.Message.OrderId == orderId);
        Assert.Equal((await _payments.FindAsync(orderId)).Id, published.Message.PaymentId);
        Assert.Equal(Assert.Single(await _payments.OutboxAsync(orderId)).Id.ToString(), published.MessageId);
    }

    [Fact]
    public async Task APaidOrder_CannotBePaidAgain()
    {
        (Guid orderId, Guid customerId) = await _payments.PaidPaymentAsync();

        Assert.Equal(ErrorType.Conflict, (await _payments.ClientSecretAsync(orderId, customerId)).FirstError.Type);
        Assert.Equal(ErrorType.Conflict, (await _payments.FakeResultAsync(orderId, customerId, true)).FirstError.Type);
    }

    [Fact]
    public async Task AFakeResult_NeedsAStartedPaymentOfTheCustomer()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();
        await _payments.RequestAsync(orderId, customerId);

        Assert.Equal(ErrorType.Conflict, (await _payments.FakeResultAsync(orderId, customerId, true)).FirstError.Type);
        Assert.Equal(ErrorType.NotFound, (await _payments.FakeResultAsync(orderId, Guid.NewGuid(), true)).FirstError.Type);
        Assert.Equal(PaymentStatus.AwaitingPayment, (await _payments.FindAsync(orderId)).Status);
    }

    [Fact]
    public async Task AResultForAnUnknownPayment_IsIgnored()
    {
        Exception? error = await Record.ExceptionAsync(() => _payments.RunAsync<GatewayResultRecorder>(recorder =>
            recorder.RecordAsync(new GatewayResult($"unknown_{Guid.NewGuid()}", GatewayOutcome.PaymentSucceeded), CancellationToken.None)));

        Assert.Null(error);
    }
}
