using System.Data;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Application.Telemetry;
using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

/// <summary>A new DbContext and a new READ COMMITTED transaction for one booking attempt.</summary>
internal sealed class BookingSession : IBookingSession
{
    private readonly SchedulerDbContext _db;

    private BookingSession(SchedulerDbContext db) => _db = db;

    public static async Task<BookingSession> BeginAsync(
        IDbContextFactory<SchedulerDbContext> contextFactory, CancellationToken cancellationToken)
    {
        var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        try
        {
            await Translate(() => db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken));
            return new BookingSession(db);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    public Task<ResourceSchedule> LockAndLoadAsync(
        Guid dealershipId, DateOnly localDate, TimeRange day, CancellationToken cancellationToken) =>
        Translate(async () =>
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                await DealershipDayLock.AcquireAsync(_db, dealershipId, localDate, cancellationToken);
            }
            finally
            {
                var waited = Stopwatch.GetElapsedTime(started);
                SchedulerTelemetry.LockWait.Record(waited.TotalSeconds);
                Activity.Current?.SetTag("scheduler.lock_wait_ms", Math.Round(waited.TotalMilliseconds, 1));
            }

            return await ResourceLoader.LoadAsync(_db, dealershipId, day, cancellationToken);
        });

    public Task SaveAsync(AppointmentDetails appointment, CancellationToken cancellationToken) =>
        Translate(async () =>
        {
            _db.Appointments.Add(AppointmentMapping.ToEntity(appointment));
            await _db.SaveChangesAsync(cancellationToken);
            await _db.Database.CommitTransactionAsync(cancellationToken);
            return true;
        });

    // Disposing the context ends the transaction; if it was not committed, PostgreSQL rolls it back.
    public ValueTask DisposeAsync() => _db.DisposeAsync();

    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException && PostgresFailures.Classify(exception) is { } failure)
        {
            throw new StorageException(failure, exception);
        }
    }
}
