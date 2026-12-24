using System.Diagnostics;
using ErrorOr;
using JasperFx;
using JasperFx.Events;
using Marten;
using Modular.Orders.Errors;

namespace Modular.Orders.UseCases.Orders.Models;

internal static class OrderTransaction
{
    private const int MaxAttempts = 5;

    public static async Task<ErrorOr<TEvent>> RunAsync<TEvent>(IOrderStore store, Guid orderId, Func<Order, ErrorOr<TEvent>> decide,
        CancellationToken cancellationToken) where TEvent : class
    {
        int attempt = 0;

        while (true)
        {
            attempt++;
            await using IDocumentSession session = store.LightweightSession();
            session.CorrelationId = Activity.Current?.Id;

            IEventStream<Order> stream = await session.Events.FetchForWriting<Order>(orderId, cancellationToken);

            if (stream.Aggregate is null)
            {
                return OrderErrors.NotFound(orderId);
            }

            ErrorOr<TEvent> decision = decide(stream.Aggregate);

            if (decision.IsError)
            {
                return decision;
            }

            stream.AppendOne(decision.Value);

            try
            {
                await session.SaveChangesAsync(cancellationToken);
                return decision;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), cancellationToken);
            }
        }
    }
}
