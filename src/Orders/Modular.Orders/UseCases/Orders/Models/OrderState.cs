using System.Text.Json.Serialization;

namespace Modular.Orders.UseCases.Orders.Models;

[JsonConverter(typeof(JsonStringEnumConverter<OrderState>))]
public enum OrderState
{
    Placed,
    AwaitingPayment,
    Paid,
    Shipped,
    Canceled
}
