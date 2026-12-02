using Microsoft.EntityFrameworkCore;

namespace UnifiedServiceScheduler.Infrastructure.Persistence.Seeding;

/// <summary>Creates or updates the tables, then adds the sample data to an empty database.</summary>
public sealed class DatabaseSetup(IDbContextFactory<SchedulerDbContext> contextFactory)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);

        if (!await db.Dealerships.AnyAsync(cancellationToken))
        {
            SeedData.AddTo(db);
            await db.SaveChangesAsync(cancellationToken); // One transaction: all of it, or none.
        }
    }
}
