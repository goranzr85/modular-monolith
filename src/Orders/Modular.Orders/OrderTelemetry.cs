using System.Diagnostics.Metrics;

namespace Modular.Orders;

internal static class OrderTelemetry
{
    private static readonly Meter Meter = new("Modular.Orders");

    internal static readonly Counter<long> StuckOrders =
        Meter.CreateCounter<long>("orders.stuck_in_placed", description: "Orders found waiting too long for their stock to be reserved.");
}
