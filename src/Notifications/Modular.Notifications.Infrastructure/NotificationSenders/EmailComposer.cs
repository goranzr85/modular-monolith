using System.Globalization;
using Modular.Common.Events;
using Modular.Notifications.Customers;
using Modular.Orders.IntegrationEvents;
using Modular.Payments.IntegrationEvents;

namespace Modular.Notifications.Infrastructure.NotificationSenders;

internal static class EmailComposer
{
    public static Guid CustomerIdOf(IOrderMessage message) => message switch
    {
        OrderPaidIntegrationEvent paid => paid.CustomerId,
        OrderShippedIntegrationEvent shipped => shipped.CustomerId,
        OrderCanceledIntegrationEvent canceled => canceled.CustomerId,
        PaymentRefundedIntegrationEvent refunded => refunded.CustomerId,
        _ => throw NoEmailFor(message)
    };

    public static Email Compose(IOrderMessage message, Customer customer, string shopUrl)
    {
        string number = message.OrderId.ToString()[..8];

        (string subject, IEnumerable<string> content) = message switch
        {
            OrderPaidIntegrationEvent paid => ($"Order {number} is confirmed", Describe(paid)),
            OrderShippedIntegrationEvent shipped => ($"Order {number} has shipped", Describe(shipped)),
            OrderCanceledIntegrationEvent canceled => ($"Order {number} was canceled", Describe(canceled)),
            PaymentRefundedIntegrationEvent refunded => ($"Your money for order {number} was returned", Describe(refunded)),
            _ => throw NoEmailFor(message)
        };

        string[] body =
        [
            $"Hello {customer.FullName.FirstName},",
            "",
            .. content,
            "",
            $"Your order: {shopUrl.TrimEnd('/')}/orders/{message.OrderId}",
            ""
        ];

        return new Email($"{customer.FullName.FirstName} {customer.FullName.LastName}", customer.Email, subject, string.Join('\n', body));
    }

    private static IEnumerable<string> Describe(OrderPaidIntegrationEvent paid) =>
    [
        "Thank you, we received your payment. Your order is confirmed.",
        "",
        .. paid.Items.Select(item => $"{item.Quantity} x {item.Name}, {Money(item.Price)} each"),
        $"Total: {Money(paid.Total)}",
        .. DeliveredTo(paid.Recipient, paid.ShippingAddress),
        "",
        "You can cancel the order until it ships."
    ];

    private static IEnumerable<string> Describe(OrderShippedIntegrationEvent shipped) =>
    [
        "Your order is on its way.",
        "",
        .. shipped.Products.Select(item => $"{item.Quantity} x {item.ProductName}"),
        .. DeliveredTo(shipped.Recipient, shipped.ShippingAddress)
    ];

    private static IEnumerable<string> Describe(OrderCanceledIntegrationEvent canceled) =>
    [
        canceled.Reason switch
        {
            CancellationReason.OutOfStock => "Your order was canceled, because we do not have enough of these products:",
            CancellationReason.PaymentExpired => "Your order was canceled, because it was not paid in time.",
            CancellationReason.CanceledByCustomer => "Your order was canceled, as you asked.",
            CancellationReason.CanceledByOperator => "Your order was canceled by the shop.",
            _ => "Your order was canceled."
        },
        .. canceled.MissingSkus.Select(sku => canceled.Items.FirstOrDefault(item => item.Sku == sku)?.Name ?? sku),
        "",
        canceled switch
        {
            { WasPaid: true } => $"We are refunding the full amount, {Money(canceled.Total)}, and will write to you when it is done.",
            { Reason: CancellationReason.OutOfStock } => "You were not charged.",
            _ => "We have not recorded a payment for it. If one still arrives, we will refund it in full."
        }
    ];

    private static IEnumerable<string> Describe(PaymentRefundedIntegrationEvent refunded) =>
        [$"We returned {Money(refunded.Amount)}, the full amount you paid for this order."];

    private static IEnumerable<string> DeliveredTo(string? recipient, ShippedTo? address) => address is null
        ? []
        : ["", "Delivery address:", recipient ?? "", address.Street, $"{address.City}, {address.State} {address.Zip}"];

    private static string Money(decimal amount) => string.Create(CultureInfo.InvariantCulture, $"${amount:#,##0.00}");

    private static InvalidOperationException NoEmailFor(IOrderMessage message) =>
        new($"There is no email for {message.GetType().Name}.");
}
