using System.Diagnostics;
using OpenTelemetry;

namespace Microsoft.Extensions.Hosting;

internal sealed class OrderIdProcessor : BaseProcessor<Activity>
{
    private const string OrderIdKey = "order.id";

    public override void OnStart(Activity data)
    {
        if (data.Parent?.GetTagItem(OrderIdKey) is { } orderId)
        {
            data.SetTag(OrderIdKey, orderId);
        }
    }
}
