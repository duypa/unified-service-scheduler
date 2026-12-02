using Npgsql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Database;

/// <summary>Direct SQL: the database refuses bad data whatever the application does.</summary>
public class ConstraintTests(PostgresFixture postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> OverlapsWithNineToTen => new()
    {
        { "09:00", "10:00" }, // identical
        { "08:30", "09:15" }, // start
        { "09:15", "09:45" }, // inside
        { "09:45", "10:30" }, // end
        { "08:00", "11:00" }, // around
    };

    [Theory]
    [MemberData(nameof(OverlapsWithNineToTen))]
    public async Task Rejects_a_technician_in_two_overlapping_appointments(string start, string end) =>
        await AssertSecondIsRejected("23P01", "ex_appointments_technician", (first, second) =>
            second.Between(start, end) with { TechnicianId = first.TechnicianId });

    [Theory]
    [MemberData(nameof(OverlapsWithNineToTen))]
    public async Task Rejects_a_bay_in_two_overlapping_appointments(string start, string end) =>
        await AssertSecondIsRejected("23P01", "ex_appointments_service_bay", (first, second) =>
            second.Between(start, end) with { ServiceBayId = first.ServiceBayId });

    [Theory]
    [MemberData(nameof(OverlapsWithNineToTen))]
    public async Task Rejects_a_vehicle_in_two_overlapping_appointments(string start, string end) =>
        await AssertSecondIsRejected("23P01", "ex_appointments_vehicle", (first, second) =>
            second.Between(start, end) with { VehicleId = first.VehicleId });

    [Fact]
    public async Task Rejects_a_vehicle_at_two_dealerships_at_the_same_time()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var here = await TestDealership.CreateAsync(connection, Cancellation);
        var elsewhere = await TestDealership.CreateAsync(connection, Cancellation);
        await AppointmentRow.First(here).InsertAsync(connection, Cancellation);

        await AssertRejected(
            connection, "23P01", "ex_appointments_vehicle",
            AppointmentRow.First(elsewhere) with { CustomerId = here.CustomerId, VehicleId = here.Vehicle1 });
    }

    [Fact]
    public async Task Accepts_different_technicians_bays_and_vehicles_at_the_same_time()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);

        await AppointmentRow.First(dealership).InsertAsync(connection, Cancellation);
        await AppointmentRow.Second(dealership).InsertAsync(connection, Cancellation);
    }

    [Fact]
    public async Task Accepts_back_to_back_appointments_of_the_same_technician_bay_and_vehicle()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);

        await AppointmentRow.First(dealership).InsertAsync(connection, Cancellation);
        await AppointmentRow.First(dealership).Between("08:00", "09:00").InsertAsync(connection, Cancellation);
        await AppointmentRow.First(dealership).Between("10:00", "11:00").InsertAsync(connection, Cancellation);
    }

    [Fact]
    public async Task Accepts_a_booking_in_a_cancelled_time()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);
        var row = AppointmentRow.First(dealership);

        await (row with { Status = "Cancelled", CancelledAt = row.Start }).InsertAsync(connection, Cancellation);
        await row.InsertAsync(connection, Cancellation);
    }

    [Fact]
    public async Task Rejects_confirming_a_cancelled_appointment_when_its_time_is_taken()
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);
        var row = AppointmentRow.First(dealership);
        await (row with { Status = "Cancelled", CancelledAt = row.Start }).InsertAsync(connection, Cancellation);
        await row.InsertAsync(connection, Cancellation);

        await using var command = new NpgsqlCommand(
            "UPDATE appointments SET status = 'Confirmed', cancelled_utc = NULL WHERE dealership_id = $1", connection)
        {
            Parameters = { new() { Value = dealership.Id } },
        };
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Cancellation));

        Assert.Equal("23P01", error.SqlState);
    }

    [Fact]
    public async Task Rejects_a_technician_of_another_dealership() =>
        await AssertMixedDealershipsRejected("fk_appointments_technician", (row, other) =>
            row with { TechnicianId = other.Technician1 });

    [Fact]
    public async Task Rejects_a_bay_of_another_dealership() =>
        await AssertMixedDealershipsRejected("fk_appointments_service_bay", (row, other) =>
            row with { ServiceBayId = other.ServiceBay1 });

    [Fact]
    public async Task Rejects_a_service_type_of_another_dealership() =>
        await AssertMixedDealershipsRejected("fk_appointments_service_type", (row, other) =>
            row with { ServiceTypeId = other.ServiceTypeId });

    [Theory]
    [InlineData("09:00")] // An empty range overlaps nothing, so the exclusion constraints would miss it.
    [InlineData("08:00")]
    public async Task Rejects_an_end_that_is_not_after_the_start(string end) =>
        await AssertRejected("23514", "ck_appointments_time_order", row => row.Between("09:00", end));

    [Fact]
    public async Task Rejects_an_unknown_status() =>
        await AssertRejected("23514", "ck_appointments_status", row => row with { Status = "confirmed" });

    [Fact]
    public async Task Rejects_a_cancelled_appointment_without_a_cancellation_time() =>
        await AssertRejected("23514", "ck_appointments_cancelled", row => row with { Status = "Cancelled" });

    [Fact]
    public async Task Rejects_a_confirmed_appointment_with_a_cancellation_time() =>
        await AssertRejected("23514", "ck_appointments_cancelled", row => row with { CancelledAt = row.Start });

    [Theory]
    [InlineData("ck_service_types_duration", "UPDATE service_types SET duration_minutes = 0 WHERE dealership_id = $1")]
    [InlineData("ck_opening_hours_time_order", "INSERT INTO opening_hours VALUES ($1, 1, '09:00', '09:00')")]
    [InlineData("ck_opening_hours_day_of_week", "INSERT INTO opening_hours VALUES ($1, 7, '09:00', '17:00')")]
    public async Task Rejects_invalid_reference_data(string constraint, string sql)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);

        await using var command = new NpgsqlCommand(sql, connection) { Parameters = { new() { Value = dealership.Id } } };
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Cancellation));

        Assert.Equal(("23514", constraint), (error.SqlState, error.ConstraintName));
    }

    private async Task AssertSecondIsRejected(
        string sqlState, string constraint, Func<AppointmentRow, AppointmentRow, AppointmentRow> makeConflict)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);
        var first = AppointmentRow.First(dealership);
        await first.InsertAsync(connection, Cancellation);

        await AssertRejected(connection, sqlState, constraint, makeConflict(first, AppointmentRow.Second(dealership)));
    }

    private async Task AssertMixedDealershipsRejected(
        string constraint, Func<AppointmentRow, TestDealership, AppointmentRow> mix)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var here = await TestDealership.CreateAsync(connection, Cancellation);
        var other = await TestDealership.CreateAsync(connection, Cancellation);

        await AssertRejected(connection, "23503", constraint, mix(AppointmentRow.First(here), other));
    }

    private async Task AssertRejected(string sqlState, string constraint, Func<AppointmentRow, AppointmentRow> breakRule)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        var dealership = await TestDealership.CreateAsync(connection, Cancellation);

        await AssertRejected(connection, sqlState, constraint, breakRule(AppointmentRow.First(dealership)));
    }

    private static async Task AssertRejected(
        NpgsqlConnection connection, string sqlState, string constraint, AppointmentRow row)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => row.InsertAsync(connection, Cancellation));

        Assert.Equal((sqlState, constraint), (error.SqlState, error.ConstraintName));
    }
}
