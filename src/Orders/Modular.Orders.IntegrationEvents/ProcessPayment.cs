using Modular.Common;
using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;
public sealed record ProcessPayment(Guid OrderId, Guid CustomerId, Price TotalAmount) : IIntegrationEvent;
