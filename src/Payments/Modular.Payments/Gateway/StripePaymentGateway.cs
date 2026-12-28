using Stripe;

namespace Modular.Payments.Gateway;

internal sealed class StripePaymentGateway : IPaymentGateway
{
    private const string Currency = "usd";
    private const string UnexpectedState = "payment_intent_unexpected_state";
    private const string AlreadyRefunded = "charge_already_refunded";

    private readonly PaymentIntentService _paymentIntents;
    private readonly RefundService _refunds;

    public StripePaymentGateway(IStripeClient client)
    {
        _paymentIntents = new PaymentIntentService(client);
        _refunds = new RefundService(client);
    }

    public async Task<GatewayPayment> CreatePaymentAsync(Guid orderId, decimal amount, CancellationToken cancellationToken)
    {
        PaymentIntentCreateOptions options = new()
        {
            Amount = decimal.ToInt64(amount * 100m),
            Currency = Currency,
            AllowedPaymentMethodTypes = ["card"],
            Metadata = OrderMetadata(orderId)
        };

        PaymentIntent created = await _paymentIntents.CreateAsync(options,
            new RequestOptions { IdempotencyKey = orderId.ToString() }, cancellationToken);

        return new GatewayPayment(created.Id, created.ClientSecret);
    }

    public async Task<CancellationAnswer> CancelPaymentAsync(string gatewayPaymentId, CancellationToken cancellationToken)
    {
        try
        {
            await _paymentIntents.CancelAsync(gatewayPaymentId, cancellationToken: cancellationToken);
            return CancellationAnswer.Canceled;
        }
        catch (StripeException exception) when (exception.StripeError?.Code == UnexpectedState)
        {
            PaymentIntent current = await _paymentIntents.GetAsync(gatewayPaymentId, cancellationToken: cancellationToken);

            switch (current.Status)
            {
                case "succeeded":
                    return CancellationAnswer.AlreadyPaid;
                case "canceled":
                    return CancellationAnswer.Canceled;
                default:
                    throw;
            }
        }
    }

    public async Task<string> RefundAsync(Guid orderId, string gatewayPaymentId, CancellationToken cancellationToken)
    {
        RefundCreateOptions options = new() { PaymentIntent = gatewayPaymentId, Metadata = OrderMetadata(orderId) };

        try
        {
            return (await _refunds.CreateAsync(options, cancellationToken: cancellationToken)).Id;
        }
        catch (StripeException exception) when (exception.StripeError?.Code == AlreadyRefunded)
        {
            StripeList<Refund> known = await _refunds.ListAsync(new RefundListOptions { PaymentIntent = gatewayPaymentId, Limit = 1 },
                cancellationToken: cancellationToken);

            if (known.Data.Count == 0)
            {
                throw;
            }

            return known.Data[0].Id;
        }
    }

    private static Dictionary<string, string> OrderMetadata(Guid orderId) => new() { ["order_id"] = orderId.ToString() };
}
