using Microsoft.EntityFrameworkCore;
using Npgsql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Database;

public class SchemaTests(PostgresFixture postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The definition as well as the name, so that a constraint cannot be weakened without a failing test.
    [Theory]
    [InlineData("ex_appointments_technician",
        "EXCLUDE USING gist (technician_id WITH =, tstzrange(start_utc, end_utc, '[)'::text) WITH &&) WHERE ((status = 'Confirmed'::text))")]
    [InlineData("ex_appointments_service_bay",
        "EXCLUDE USING gist (service_bay_id WITH =, tstzrange(start_utc, end_utc, '[)'::text) WITH &&) WHERE ((status = 'Confirmed'::text))")]
    [InlineData("ex_appointments_vehicle",
        "EXCLUDE USING gist (vehicle_id WITH =, tstzrange(start_utc, end_utc, '[)'::text) WITH &&) WHERE ((status = 'Confirmed'::text))")]
    [InlineData("ck_appointments_time_order", "CHECK ((end_utc > start_utc))")]
    [InlineData("ck_appointments_status", "CHECK ((status = ANY (ARRAY['Confirmed'::text, 'Cancelled'::text])))")]
    [InlineData("ck_appointments_cancelled", "CHECK (((status = 'Cancelled'::text) = (cancelled_utc IS NOT NULL)))")]
    [InlineData("ck_service_types_duration", "CHECK ((duration_minutes > 0))")]
    [InlineData("ck_opening_hours_day_of_week", "CHECK (((day_of_week >= 0) AND (day_of_week <= 6)))")]
    [InlineData("ck_opening_hours_time_order", "CHECK ((closes_at > opens_at))")]
    [InlineData("fk_appointments_technician",
        "FOREIGN KEY (technician_id, dealership_id) REFERENCES technicians(id, dealership_id)")]
    [InlineData("fk_appointments_service_bay",
        "FOREIGN KEY (service_bay_id, dealership_id) REFERENCES service_bays(id, dealership_id)")]
    [InlineData("fk_appointments_service_type",
        "FOREIGN KEY (service_type_id, dealership_id) REFERENCES service_types(id, dealership_id)")]
    public async Task Constraint_exists_with_its_full_definition(string name, string definition)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = $1 AND convalidated", connection)
        {
            Parameters = { new() { Value = name } },
        };

        Assert.Equal(definition, await command.ExecuteScalarAsync(Cancellation));
    }

    [Fact]
    public async Task Migrations_match_the_model()
    {
        await using var db = postgres.CreateDbContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
