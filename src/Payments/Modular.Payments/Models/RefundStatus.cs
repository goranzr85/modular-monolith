using System.Text.Json.Serialization;

namespace Modular.Payments.Models;

[JsonConverter(typeof(JsonStringEnumConverter<RefundStatus>))]
public enum RefundStatus
{
    Pending,
    Completed,
    Failed
}
