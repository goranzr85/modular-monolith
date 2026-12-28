using Modular.Common.Events;

namespace Modular.Warehouse.IntegrationEvents;

public sealed record StockReservedIntegrationEvent(Guid OrderId) : IIntegrationEvent, IOrderMessage;
