using ErrorOr;
using Marten;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Cancel;
using Modular.Orders.UseCases.Orders.Models;
using Quartz;

namespace Modular.Orders.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
internal sealed class CheckWaitingOrdersJob : IJob
{
    private static readonly TimeSpan LongestReservation = TimeSpan.FromMinutes(5);

    private readonly IOrderStore _store;
    private readonly CancelOrderCommandHandler _cancelOrder;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CheckWaitingOrdersJob> _logger;

    public CheckWaitingOrdersJob(IOrderStore store, CancelOrderCommandHandler cancelOrder, TimeProvider timeProvider,
        ILogger<CheckWaitingOrdersJob> logger)
    {
        _store = store;
        _cancelOrder = cancelOrder;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task Execute(IJobExecutionContext context) => CheckAsync(context.CancellationToken);

    internal async Task CheckAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        DateTimeOffset placedBefore = now - LongestReservation;

        await using IQuerySession session = _store.QuerySession();

        IReadOnlyList<Guid> overdue = await session.Query<OrderView>()
            .Where(order => order.State == OrderState.AwaitingPayment && order.PaymentDeadline <= now)
            .Select(order => order.Id)
            .ToListAsync(cancellationToken);

        IReadOnlyList<Guid> stuck = await session.Query<OrderView>()
            .Where(order => order.State == OrderState.Placed && order.PlacedAt < placedBefore)
            .Select(order => order.Id)
            .ToListAsync(cancellationToken);

        foreach (Guid orderId in stuck)
        {
            using IDisposable? orderScope = OrderTracing.BeginLogScope(_logger, orderId);
            _logger.LogError("Order {OrderId} has waited for its stock for more than {Minutes} minutes.", orderId, LongestReservation.TotalMinutes);
        }

        if (stuck.Count > 0)
        {
            OrderTelemetry.StuckOrders.Add(stuck.Count);
        }

        foreach (Guid orderId in overdue)
        {
            await ExpireAsync(orderId, cancellationToken);
        }
    }

    private async Task ExpireAsync(Guid orderId, CancellationToken cancellationToken)
    {
        using IDisposable step = OrderTracing.Start(_logger, "order expire", orderId);

        try
        {
            ErrorOr<Unit> result = await _cancelOrder.Handle(new CancelOrderCommand(orderId, CancellationReason.PaymentExpired), cancellationToken);

            if (result.IsError)
            {
                _logger.LogInformation("Order {OrderId} did not expire: {Reason}", orderId, result.FirstError.Description);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Order {OrderId} could not be expired; the next run tries again.", orderId);
        }
    }
}
