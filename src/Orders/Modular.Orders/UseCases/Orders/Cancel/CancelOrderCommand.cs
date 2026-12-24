using ErrorOr;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Orders.Errors;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.UseCases.Orders.Cancel;

internal sealed record CancelOrderCommand(Guid OrderId, CancellationReason Reason, Guid? CustomerId = null);

internal sealed class CancelOrderCommandHandler
{
    private readonly IOrderStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CancelOrderCommandHandler> _logger;

    public CancelOrderCommandHandler(IOrderStore store, TimeProvider timeProvider, ILogger<CancelOrderCommandHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ErrorOr<Unit>> Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        ErrorOr<OrderCanceled> result = await OrderTransaction.RunAsync(_store, command.OrderId, order => Decide(order, command), cancellationToken);

        if (result.IsError)
        {
            return result.Errors;
        }

        _logger.LogInformation("Order {OrderId} was canceled: {Reason}.", command.OrderId, command.Reason);

        return Unit.Value;
    }

    private ErrorOr<OrderCanceled> Decide(Order order, CancelOrderCommand command)
    {
        if (command.CustomerId is { } customerId && customerId != order.CustomerId)
        {
            return OrderErrors.NotFound(command.OrderId);
        }

        return order.Cancel(command.Reason, [], _timeProvider.GetUtcNow());
    }
}
