using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;

public sealed record RequestPayment(Guid OrderId, Guid CustomerId, decimal Amount) : IIntegrationCommand, IOrderMessage;
