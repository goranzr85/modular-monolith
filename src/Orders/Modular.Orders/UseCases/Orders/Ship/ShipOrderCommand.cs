using ErrorOr;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.UseCases.Orders.Ship;

internal sealed record ShipOrderCommand(Guid OrderId, string ShippedBy);

internal sealed class ShipOrderCommandHandler
{
    private readonly IOrderStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ShipOrderCommandHandler> _logger;

    public ShipOrderCommandHandler(IOrderStore store, TimeProvider timeProvider, ILogger<ShipOrderCommandHandler> logger)
    {
        _store = store;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ErrorOr<Unit>> Handle(ShipOrderCommand command, CancellationToken cancellationToken)
    {
        ErrorOr<OrderShipped> result = await OrderTransaction.RunAsync(_store, command.OrderId,
            order => order.Ship(command.ShippedBy, _timeProvider.GetUtcNow()), cancellationToken);

        if (result.IsError)
        {
            return result.Errors;
        }

        _logger.LogInformation("Order {OrderId} was shipped.", command.OrderId);

        return Unit.Value;
    }
}
