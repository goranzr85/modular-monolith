using Modular.Common;
using Modular.Payments.Gateway;
using Modular.Payments.Infrastructure;
using Modular.Payments.IntegrationEvents;
using Modular.Payments.Models.DomainEvents;
using Xunit;

namespace Modular.Payments.IntegrationTests;

[Collection(nameof(PaymentsCollection))]
public sealed class RefundMessageTests
{
    private readonly PaymentsFixture _payments;

    public RefundMessageTests(PaymentsFixture payments)
    {
        _payments = payments;
    }

    [Fact]
    public async Task ACompletedRefund_IsAnnouncedOnce_AlsoWhenItIsReportedTwice()
    {
        Guid orderId = await RefundingAsync();

        await _payments.ReportAsync(orderId, GatewayOutcome.RefundCompleted);
        await _payments.ReportAsync(orderId, GatewayOutcome.RefundCompleted);
        await _payments.ProcessOutboxAsync();

        OutboxMessage announced = Assert.Single(await RefundMessagesAsync(orderId));
        Assert.NotNull(announced.ProcessedOnUtc);
        Assert.Null(announced.Error);
    }

    [Fact]
    public async Task AFailedRefund_IsNotAnnounced()
    {
        Guid orderId = await RefundingAsync();

        await _payments.ReportAsync(orderId, GatewayOutcome.RefundFailed);

        Assert.Empty(await RefundMessagesAsync(orderId));
    }

    [Fact]
    public void TheMessage_CarriesTheOrderTheCustomerAndTheAmount()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();

        Assert.Equal(new PaymentRefundedIntegrationEvent(orderId, customerId, 20m),
            DomainToIntegrationEventConverter.Convert(new PaymentRefundedEvent(orderId, customerId, 20m)));
    }

    private async Task<Guid> RefundingAsync()
    {
        (Guid orderId, Guid customerId) = await _payments.PaidPaymentAsync();
        await _payments.CancelAsync(orderId, customerId);
        await _payments.CallGatewayAsync();

        return orderId;
    }

    private async Task<OutboxMessage[]> RefundMessagesAsync(Guid orderId) =>
        (await _payments.OutboxAsync(orderId)).Where(message => message.Content.Contains(nameof(PaymentRefundedEvent))).ToArray();
}
