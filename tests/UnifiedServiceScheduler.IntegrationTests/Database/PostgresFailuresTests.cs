using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Domain.Appointments;
using UnifiedServiceScheduler.Infrastructure.Persistence;
using UnifiedServiceScheduler.Infrastructure.Persistence.Entities;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Database;

/// <summary>Real failures, raised through EF Core, because it wraps them in different ways.</summary>
public class PostgresFailuresTests(PostgresFixture postgres)
{
    private static readonly DateOnly Day = new(2027, 1, 4);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(StorageFailure.TechnicianTaken)]
    [InlineData(StorageFailure.ServiceBayTaken)]
    [InlineData(StorageFailure.VehicleTaken)]
    public async Task Overlapping_appointment_names_the_resource_that_was_taken(StorageFailure expected)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var at = await TestDealership.CreateAsync(connection, Cancellation);
        await AppointmentRow.First(at).InsertAsync(connection, Cancellation);

        await using var db = postgres.CreateDbContext();
        db.Appointments.Add(Appointment(
            at,
            technicianId: expected == StorageFailure.TechnicianTaken ? at.Technician1 : at.Technician2,
            serviceBayId: expected == StorageFailure.ServiceBayTaken ? at.ServiceBay1 : at.ServiceBay2,
            vehicleId: expected == StorageFailure.VehicleTaken ? at.Vehicle1 : at.Vehicle2));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Cancellation));

        Assert.Equal(expected, PostgresFailures.Classify(error));
    }

    [Fact]
    public async Task Lock_wait_that_is_too_long_is_a_lock_timeout()
    {
        var dealershipId = Guid.NewGuid();
        await using var first = postgres.CreateDbContext();
        await using var firstTransaction = await first.Database.BeginTransactionAsync(Cancellation);
        await DealershipDayLock.AcquireAsync(first, dealershipId, Day, Cancellation);

        await using var second = postgres.CreateDbContext();
        await using var secondTransaction = await second.Database.BeginTransactionAsync(Cancellation);
        var error = await Assert.ThrowsAnyAsync<Exception>(
            () => DealershipDayLock.AcquireAsync(second, dealershipId, Day, Cancellation));

        Assert.Equal(StorageFailure.LockTimeout, PostgresFailures.Classify(error));
    }

    [Fact]
    public async Task Deadlock_is_transient()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await using var first = postgres.CreateDbContext();
        await using var firstTransaction = await first.Database.BeginTransactionAsync(Cancellation);
        await using var second = postgres.CreateDbContext();
        await using var secondTransaction = await second.Database.BeginTransactionAsync(Cancellation);
        await DealershipDayLock.AcquireAsync(first, firstId, Day, Cancellation);
        await DealershipDayLock.AcquireAsync(second, secondId, Day, Cancellation);

        // Each now waits for the other. PostgreSQL ends one of them after about a second.
        var errors = await Task.WhenAll(
            Record.ExceptionAsync(() => AcquireThenRollBack(first, secondId)).AsTask(),
            Record.ExceptionAsync(() => AcquireThenRollBack(second, firstId)).AsTask());

        var error = Assert.Single(errors, error => error is not null);
        Assert.Equal(StorageFailure.Transient, PostgresFailures.Classify(error!));

        async Task AcquireThenRollBack(SchedulerDbContext db, Guid id)
        {
            try
            {
                await DealershipDayLock.AcquireAsync(db, id, Day, Cancellation);
            }
            finally
            {
                await db.Database.RollbackTransactionAsync(Cancellation);
            }
        }
    }

    [Fact]
    public async Task Serialization_failure_is_transient()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var at = await TestDealership.CreateAsync(connection, Cancellation);

        await using var db = postgres.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, Cancellation);
        await db.Dealerships.CountAsync(Cancellation); // Takes the snapshot.
        await using var rename = new NpgsqlCommand($"UPDATE dealerships SET name = 'A' WHERE id = '{at.Id}'", connection);
        await rename.ExecuteNonQueryAsync(Cancellation);
        var error = await Assert.ThrowsAnyAsync<Exception>(() => db.Dealerships
            .Where(row => row.Id == at.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, "B"), Cancellation));

        Assert.Equal(StorageFailure.Transient, PostgresFailures.Classify(error));
    }

    [Fact]
    public async Task Unreachable_database_is_unavailable()
    {
        await using var db = new SchedulerDbContext(new DbContextOptionsBuilder<SchedulerDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2").Options);

        var error = await Assert.ThrowsAnyAsync<Exception>(() => db.Dealerships.CountAsync(Cancellation));

        Assert.Equal(StorageFailure.Unavailable, PostgresFailures.Classify(error));
    }

    [Fact]
    public async Task Connection_ended_by_the_server_is_unavailable()
    {
        await using var db = postgres.CreateDbContext();

        var error = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_terminate_backend(pg_backend_pid())", Cancellation));

        Assert.Equal(StorageFailure.Unavailable, PostgresFailures.Classify(error));
    }

    [Fact]
    public async Task Broken_foreign_key_is_not_an_expected_failure()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var at = await TestDealership.CreateAsync(connection, Cancellation);

        await using var db = postgres.CreateDbContext();
        db.Appointments.Add(Appointment(at, Guid.NewGuid(), at.ServiceBay1, at.Vehicle1));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Cancellation));

        Assert.Null(PostgresFailures.Classify(error));
    }

    [Fact]
    public void Error_that_is_not_from_the_database_is_not_an_expected_failure() =>
        Assert.Null(PostgresFailures.Classify(new InvalidOperationException("Outer", new ArgumentException("Inner"))));

    private static AppointmentEntity Appointment(TestDealership at, Guid technicianId, Guid serviceBayId, Guid vehicleId)
    {
        var start = new DateTimeOffset(2027, 1, 4, 9, 30, 0, TimeSpan.Zero);
        return new AppointmentEntity
        {
            Id = Guid.NewGuid(),
            DealershipId = at.Id,
            CustomerId = at.CustomerId,
            VehicleId = vehicleId,
            ServiceTypeId = at.ServiceTypeId,
            TechnicianId = technicianId,
            ServiceBayId = serviceBayId,
            StartUtc = start,
            EndUtc = start.AddHours(1),
            Status = AppointmentStatus.Confirmed,
            CreatedUtc = start,
        };
    }
}
