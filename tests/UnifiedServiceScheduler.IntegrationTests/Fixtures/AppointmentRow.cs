using System.Globalization;
using Npgsql;

namespace UnifiedServiceScheduler.IntegrationTests.Fixtures;

/// <summary>A row for direct SQL, so that tests prove what the database itself accepts.</summary>
public sealed record AppointmentRow(
    Guid DealershipId, Guid CustomerId, Guid VehicleId, Guid ServiceTypeId, Guid TechnicianId, Guid ServiceBayId)
{
    /// <summary>Leave empty for a new id on every insert, also for copies made with `with`.</summary>
    public Guid? Id { get; init; }

    public DateTime Start { get; init; } = At("09:00");

    public DateTime End { get; init; } = At("10:00");

    public string Status { get; init; } = "Confirmed";

    public DateTime? CancelledAt { get; init; }

    /// <summary>The first technician, bay and vehicle, 09:00-10:00.</summary>
    public static AppointmentRow First(TestDealership at) =>
        new(at.Id, at.CustomerId, at.Vehicle1, at.ServiceTypeId, at.Technician1, at.ServiceBay1);

    /// <summary>The second technician, bay and vehicle, so that it conflicts with nothing in the first.</summary>
    public static AppointmentRow Second(TestDealership at) =>
        new(at.Id, at.CustomerId, at.Vehicle2, at.ServiceTypeId, at.Technician2, at.ServiceBay2);

    public AppointmentRow Between(string start, string end) => this with { Start = At(start), End = At(end) };

    public async Task InsertAsync(
        NpgsqlConnection connection, CancellationToken cancellationToken, NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO appointments (id, dealership_id, customer_id, vehicle_id, service_type_id, technician_id,
                                      service_bay_id, start_utc, end_utc, status, created_utc, cancelled_utc)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $8, $11)
            """,
            connection,
            transaction)
        {
            Parameters =
            {
                new() { Value = Id ?? Guid.NewGuid() },
                new() { Value = DealershipId },
                new() { Value = CustomerId },
                new() { Value = VehicleId },
                new() { Value = ServiceTypeId },
                new() { Value = TechnicianId },
                new() { Value = ServiceBayId },
                new() { Value = Start },
                new() { Value = End },
                new() { Value = Status },
                new() { Value = (object?)CancelledAt ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.TimestampTz },
            },
        };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static DateTime At(string time) =>
        new(new DateOnly(2027, 1, 4), TimeOnly.Parse(time, CultureInfo.InvariantCulture), DateTimeKind.Utc);
}
