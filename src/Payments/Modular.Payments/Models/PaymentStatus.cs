using System.Text.Json.Serialization;

namespace Modular.Payments.Models;

[JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
public enum PaymentStatus
{
    AwaitingPayment,
    Paid,
    Canceled
}
