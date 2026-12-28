using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;

public sealed record ReserveStock(Guid OrderId, ReserveStockItem[] Items) : IIntegrationCommand, IOrderMessage;

public sealed record ReserveStockItem(string Sku, uint Quantity);
