using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;

public sealed record ReserveStock(Guid OrderId, ReserveStockItem[] Items) : IIntegrationCommand;

public sealed record ReserveStockItem(string Sku, uint Quantity);
