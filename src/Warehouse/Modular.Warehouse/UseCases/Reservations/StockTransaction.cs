using System.Diagnostics;
using JasperFx;
using Marten;
using Marten.Exceptions;

namespace Modular.Warehouse.UseCases.Reservations;

internal static class StockTransaction
{
    private const int MaxAttempts = 5;

    public static async Task RunAsync(IWarehouseStore store, Func<IDocumentSession, Task> decide, CancellationToken cancellationToken)
    {
        int attempt = 0;

        while (true)
        {
            attempt++;
            await using IDocumentSession session = store.LightweightSession();
            session.CorrelationId = Activity.Current?.Id;

            try
            {
                await decide(session);
                await session.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && ex is (ConcurrencyException or ExistingStreamIdCollisionException))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), cancellationToken);
            }
        }
    }
}
