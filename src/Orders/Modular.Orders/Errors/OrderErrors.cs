using System.Globalization;
using ErrorOr;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.Errors;

internal sealed record CurrentPrice(string Sku, decimal Price);

internal static class OrderErrors
{
    internal static Error NotFound(Guid orderId) =>
        Error.NotFound("Order.NotFound", $"Order '{orderId}' was not found.");

    internal static Error IdIsTaken() =>
        Error.Conflict("Order.IdIsTaken", "This order id cannot be used.");

    internal static Error NotAllowed(Guid orderId, OrderState state) =>
        Error.Conflict("Order.NotAllowed", $"Order {orderId.ToString()[..8]} cannot be changed this way, because it is {Describe(state)}.");

    internal static Error TotalOutOfRange(decimal smallest, decimal largest) =>
        Error.Validation("Order.TotalOutOfRange", string.Create(CultureInfo.InvariantCulture, $"The total must be from {smallest} to {largest} USD."));

    internal static Error UnknownProducts(string[] skus) =>
        Error.Conflict("Order.UnknownProducts", $"These products cannot be ordered: {string.Join(", ", skus)}.",
            new Dictionary<string, object> { ["unknownSkus"] = skus });

    internal static Error PricesChanged(CurrentPrice[] prices) =>
        Error.Conflict("Order.PricesChanged", "Some prices have changed. Check the new total and place the order again.",
            new Dictionary<string, object> { ["prices"] = prices });

    private static string Describe(OrderState state) => state switch
    {
        OrderState.Placed => "waiting for its stock",
        OrderState.AwaitingPayment => "awaiting payment",
        OrderState.Paid => "paid",
        OrderState.Shipped => "shipped",
        _ => "canceled"
    };
}
