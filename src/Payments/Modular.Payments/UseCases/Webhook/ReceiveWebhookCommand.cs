using ErrorOr;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Payments.Errors;
using Modular.Payments.Gateway;
using Stripe;

namespace Modular.Payments.UseCases.Webhook;

internal sealed record ReceiveWebhookCommand(string Payload, string? Signature);

internal sealed class ReceiveWebhookCommandHandler
{
    private readonly StripeSettings _settings;
    private readonly GatewayResultRecorder _recorder;
    private readonly ILogger<ReceiveWebhookCommandHandler> _logger;

    public ReceiveWebhookCommandHandler(StripeSettings settings, GatewayResultRecorder recorder, ILogger<ReceiveWebhookCommandHandler> logger)
    {
        _settings = settings;
        _recorder = recorder;
        _logger = logger;
    }

    public async Task<ErrorOr<Unit>> Handle(ReceiveWebhookCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.Signature))
        {
            return PaymentErrors.BadSignature();
        }

        Event received;

        try
        {
            received = EventUtility.ConstructEvent(command.Payload, command.Signature, _settings.WebhookSecret, throwOnApiVersionMismatch: false);
        }
        catch (StripeException exception)
        {
            _logger.LogWarning(exception, "A webhook was refused.");
            return PaymentErrors.BadSignature();
        }

        if (ResultOf(received) is { } result)
        {
            await _recorder.RecordAsync(result, cancellationToken);
        }

        return Unit.Value;
    }

    private static GatewayResult? ResultOf(Event received) => (received.Type, received.Data.Object) switch
    {
        (EventTypes.PaymentIntentSucceeded, PaymentIntent payment) => new GatewayResult(payment.Id, GatewayOutcome.PaymentSucceeded),
        (EventTypes.PaymentIntentPaymentFailed, PaymentIntent payment) => new GatewayResult(payment.Id, GatewayOutcome.PaymentDeclined),
        (EventTypes.RefundCreated or EventTypes.RefundUpdated or EventTypes.RefundFailed, Refund refund) => ResultOf(refund),
        _ => null
    };

    private static GatewayResult? ResultOf(Refund refund) => (refund.Status, refund.PaymentIntentId) switch
    {
        ("succeeded", { } paymentId) => new GatewayResult(paymentId, GatewayOutcome.RefundCompleted),
        ("failed" or "canceled", { } paymentId) => new GatewayResult(paymentId, GatewayOutcome.RefundFailed),
        _ => null
    };
}
