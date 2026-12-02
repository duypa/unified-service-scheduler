using System.Data;
using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using UnifiedServiceScheduler.Infrastructure.Persistence;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Database;

public class DealershipDayLockTests(PostgresFixture postgres)
{
    private static readonly DateOnly Day = new(2027, 1, 4);
    private readonly Guid _dealershipId = Guid.NewGuid();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Second_booking_waits_until_the_first_commits()
    {
        await using var first = await BeginAsync();
        await AcquireAsync(first, _dealershipId, Day);

        await using var second = await BeginAsync();
        var waiting = AcquireAsync(second, _dealershipId, Day);
        await Task.Delay(300, Cancellation);
        Assert.False(waiting.IsCompleted);

        await first.Database.CommitTransactionAsync(Cancellation);
        await waiting;
    }

    [Fact]
    public async Task Rolling_back_releases_the_lock()
    {
        await using var first = await BeginAsync();
        await AcquireAsync(first, _dealershipId, Day);
        await first.Database.RollbackTransactionAsync(Cancellation);

        await using var second = await BeginAsync();
        await AcquireAsync(second, _dealershipId, Day);
    }

    [Fact]
    public async Task Waiting_stops_after_two_seconds()
    {
        await using var first = await BeginAsync();
        await AcquireAsync(first, _dealershipId, Day);

        await using var second = await BeginAsync();
        var watch = Stopwatch.StartNew();
        var error = await Assert.ThrowsAnyAsync<Exception>(() => AcquireAsync(second, _dealershipId, Day));

        Assert.Equal("55P03", ((PostgresException)error.GetBaseException()).SqlState);
        Assert.InRange(watch.Elapsed.TotalSeconds, 1.9, 4);
    }

    [Fact]
    public async Task Time_limit_does_not_stay_on_the_connection()
    {
        await using var db = postgres.CreateDbContext();
        await db.Database.OpenConnectionAsync(Cancellation); // Keeps one connection for the whole test.
        await using (var transaction = await db.Database.BeginTransactionAsync(Cancellation))
        {
            await AcquireAsync(db, _dealershipId, Day);
            await transaction.CommitAsync(Cancellation);
        }

        await using var command = new NpgsqlCommand("SHOW lock_timeout", (NpgsqlConnection)db.Database.GetDbConnection());
        Assert.Equal("0", await command.ExecuteScalarAsync(Cancellation));
    }

    [Fact]
    public async Task Other_days_and_other_dealerships_do_not_wait()
    {
        await using var first = await BeginAsync();
        await AcquireAsync(first, _dealershipId, Day);

        await using var otherDay = await BeginAsync();
        await AcquireAsync(otherDay, _dealershipId, Day.AddDays(1));

        await using var otherDealership = await BeginAsync();
        await AcquireAsync(otherDealership, Guid.NewGuid(), Day);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("th-TH")] // Buddhist calendar: 2570
    [InlineData("ar-SA")] // Hijri calendar
    public async Task Key_is_the_documented_one_in_every_culture(string culture)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            $"SELECT pg_advisory_xact_lock(hashtextextended('{_dealershipId}|2027-01-04', 0))", connection, transaction);
        await command.ExecuteNonQueryAsync(Cancellation);

        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        await using var db = await BeginAsync();
        var error = await Assert.ThrowsAnyAsync<Exception>(() => AcquireAsync(db, _dealershipId, Day));

        Assert.Equal("55P03", ((PostgresException)error.GetBaseException()).SqlState);
    }

    [Fact]
    public async Task Refuses_to_run_without_a_transaction()
    {
        await using var db = postgres.CreateDbContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => AcquireAsync(db, _dealershipId, Day));
    }

    [Theory]
    [InlineData(IsolationLevel.RepeatableRead)]
    [InlineData(IsolationLevel.Serializable)]
    public async Task Refuses_an_isolation_level_that_would_read_old_data(IsolationLevel isolation)
    {
        await using var db = postgres.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(isolation, Cancellation);

        await Assert.ThrowsAsync<InvalidOperationException>(() => AcquireAsync(db, _dealershipId, Day));
    }

    [Fact]
    public async Task Data_read_after_the_wait_includes_the_booking_that_was_waited_for()
    {
        await using var setup = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(setup, Cancellation);

        await using var writer = await postgres.OpenConnectionAsync(Cancellation);
        await using var transaction = await writer.BeginTransactionAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            $"SELECT pg_advisory_xact_lock(hashtextextended('{dealership.Id}|2027-01-04', 0))", writer, transaction);
        await command.ExecuteNonQueryAsync(Cancellation);
        await AppointmentRow.First(dealership).InsertAsync(writer, Cancellation, transaction);

        await using var reader = await BeginAsync();
        var waiting = AcquireAsync(reader, dealership.Id, Day);
        await transaction.CommitAsync(Cancellation);
        await waiting;

        Assert.Equal(1, await reader.Appointments.CountAsync(row => row.DealershipId == dealership.Id, Cancellation));
    }

    private async Task<SchedulerDbContext> BeginAsync()
    {
        var db = postgres.CreateDbContext();
        await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, Cancellation);
        return db;
    }

    private static Task AcquireAsync(SchedulerDbContext db, Guid dealershipId, DateOnly date) =>
        DealershipDayLock.AcquireAsync(db, dealershipId, date, Cancellation);
}
