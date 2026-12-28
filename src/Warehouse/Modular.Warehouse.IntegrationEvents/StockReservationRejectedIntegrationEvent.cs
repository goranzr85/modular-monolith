using Modular.Common.Events;

namespace Modular.Warehouse.IntegrationEvents;

public sealed record StockReservationRejectedIntegrationEvent(Guid OrderId, string[] MissingSkus) : IIntegrationEvent, IOrderMessage;
