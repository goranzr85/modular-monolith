using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Modular.Payments;

internal static class PaymentTransaction
{
    private const int MaxAttempts = 5;

    public static async Task<TResult> RunAsync<TResult>(PaymentsDbContext dbContext, Func<Task<TResult>> change,
        CancellationToken cancellationToken)
    {
        int attempt = 0;

        while (true)
        {
            attempt++;
            dbContext.ChangeTracker.Clear();
            TResult result = await change();

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateException exception) when (attempt < MaxAttempts && IsCollision(exception))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), cancellationToken);
            }
        }
    }

    private static bool IsCollision(DbUpdateException exception) => exception is DbUpdateConcurrencyException
        || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
