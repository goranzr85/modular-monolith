using ErrorOr;
using Modular.Payments.Models;

namespace Modular.Payments.Errors;

internal static class PaymentErrors
{
    internal static Error NotFound(Guid orderId) =>
        Error.NotFound("Payment.NotFound", $"The payment of order '{orderId}' was not found.");

    internal static Error NotAwaited(PaymentStatus status) => Error.Conflict("Payment.NotAwaited",
        status is PaymentStatus.Paid ? "This order is already paid." : "This order is canceled and can no longer be paid.");

    internal static Error NotStarted() =>
        Error.Conflict("Payment.NotStarted", "Ask for the client secret before paying.");
}
