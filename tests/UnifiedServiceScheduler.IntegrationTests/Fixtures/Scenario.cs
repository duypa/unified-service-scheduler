using System.Net.Http.Json;
using Npgsql;

namespace UnifiedServiceScheduler.IntegrationTests.Fixtures;

/// <summary>
/// A new dealership, open Monday to Saturday 08:00-17:00, with two 60-minute services that need different skills.
/// Each test makes its own, so tests can run in parallel on one database.
/// </summary>
public sealed record Scenario(
    Guid DealershipId,
    Guid ServiceA,
    Guid ServiceB,
    IReadOnlyList<Guid> Technicians,
    IReadOnlyList<Guid> ServiceBays,
    IReadOnlyList<Guid> Vehicles)
{
    /// <summary>Monday 4 January 2027.</summary>
    public static readonly DateOnly Monday = new(2027, 1, 4);

    /// <param name="onlySkillA">How many of the technicians cannot do service B.</param>
    public static async Task<Scenario> CreateAsync(
        PostgresFixture postgres,
        int technicians,
        int serviceBays,
        int vehicles = 25,
        string timeZone = "Europe/London",
        int onlySkillA = 0)
    {
        var scenario = new Scenario(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), NewIds(technicians), NewIds(serviceBays), NewIds(vehicles));
        var skillA = Guid.NewGuid();
        var skillB = Guid.NewGuid();

        await using var connection = await postgres.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO dealerships VALUES (@dealership, 'Test dealership', @timeZone);
            INSERT INTO opening_hours SELECT @dealership, day, '08:00', '17:00' FROM generate_series(1, 6) AS day;
            INSERT INTO skills VALUES (@skillA, @skillA::text), (@skillB, @skillB::text);
            INSERT INTO service_types VALUES
                (@serviceA, @dealership, 'Service A', 60, @skillA), (@serviceB, @dealership, 'Service B', 60, @skillB);
            INSERT INTO technicians SELECT id, @dealership, 'Technician', true FROM unnest(@technicians) AS id;
            INSERT INTO technician_skills
                SELECT id, @skillA FROM unnest(@technicians) AS id
                UNION ALL SELECT id, @skillB FROM unnest(@technicians[@onlySkillA + 1:]) AS id;
            INSERT INTO service_bays
                SELECT id, @dealership, 'Bay ' || lpad(position::text, 2, '0'), true
                FROM unnest(@bays) WITH ORDINALITY AS bay(id, position);
            INSERT INTO customers VALUES (@customer, 'Test customer');
            INSERT INTO vehicles SELECT id, @customer, left(replace(id::text, '-', ''), 17) FROM unnest(@vehicles) AS id;
            """,
            connection)
        {
            Parameters =
            {
                new("dealership", scenario.DealershipId),
                new("timeZone", timeZone),
                new("skillA", skillA),
                new("skillB", skillB),
                new("serviceA", scenario.ServiceA),
                new("serviceB", scenario.ServiceB),
                new("technicians", scenario.Technicians.ToArray()),
                new("onlySkillA", onlySkillA),
                new("bays", scenario.ServiceBays.ToArray()),
                new("customer", Guid.NewGuid()),
                new("vehicles", scenario.Vehicles.ToArray()),
            },
        };
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        return scenario;
    }

    public Task<HttpResponseMessage> BookAsync(
        HttpClient client, string startTime, int vehicle = 0, Guid? serviceTypeId = null, Guid? vehicleId = null) =>
        client.PostAsJsonAsync(
            "/api/v1/appointments",
            new
            {
                dealershipId = DealershipId,
                vehicleId = vehicleId ?? Vehicles[vehicle],
                serviceTypeId = serviceTypeId ?? ServiceA,
                startTime,
            },
            TestContext.Current.CancellationToken);

    private static Guid[] NewIds(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
}
