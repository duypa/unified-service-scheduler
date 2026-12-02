using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

/// <summary>Makes bookings for one dealership and local day take turns. Released when the transaction ends.</summary>
public static class DealershipDayLock
{
    /// <summary>Take this before reading anything that decides the booking.</summary>
    /// <param name="localDate">The date of the start time in the dealership's time zone.</param>
    public static async Task AcquireAsync(
        SchedulerDbContext db, Guid dealershipId, DateOnly localDate, CancellationToken cancellationToken)
    {
        // Outside a transaction the lock would be released at once. A stricter isolation level would
        // read from a snapshot taken before the wait, and so miss the booking that was waited for.
        if (db.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
        {
            throw new InvalidOperationException("The lock needs a READ COMMITTED transaction.");
        }

        var key = Key(dealershipId, localDate);

        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    private static string Key(Guid dealershipId, DateOnly localDate) =>
        string.Create(CultureInfo.InvariantCulture, $"{dealershipId:D}|{localDate:yyyy-MM-dd}");
}
