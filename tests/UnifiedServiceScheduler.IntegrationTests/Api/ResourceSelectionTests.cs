using System.Net;
using Npgsql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

/// <summary>Which technicians, bays and appointments count, for both listing and booking.</summary>
public class ResourceSelectionTests(PostgresFixture postgres)
{
    private const string Nine = "2027-01-04T09:00:00Z";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cancelled_appointment_does_not_take_the_time()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await ExecuteAsync(
            """
            INSERT INTO appointments
            SELECT gen_random_uuid(), d.id, v.customer_id, v.id, @serviceA, @technician, @bay,
                   '2027-01-04 09:00Z', '2027-01-04 10:00Z', 'Cancelled', now(), now()
            FROM dealerships d, vehicles v WHERE d.id = @dealership AND v.id = @vehicle
            """,
            scenario);

        await AssertTimeIsFreeAsync(scenario, expected: true);
    }

    [Theory]
    [InlineData("UPDATE technicians SET is_active = false WHERE dealership_id = @dealership")]
    [InlineData("UPDATE service_bays SET is_active = false WHERE dealership_id = @dealership")]
    public async Task Inactive_technician_or_bay_is_not_used(string deactivate)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await ExecuteAsync(deactivate, scenario);

        await AssertTimeIsFreeAsync(scenario, expected: false);
    }

    [Fact]
    public async Task Technician_of_another_dealership_is_not_used()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 0, serviceBays: 1);
        var other = await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 1);
        await ExecuteAsync(
            "INSERT INTO technician_skills SELECT @otherTechnician, required_skill_id FROM service_types WHERE id = @serviceA",
            scenario,
            new NpgsqlParameter("otherTechnician", other.Technicians[0]));

        await AssertTimeIsFreeAsync(scenario, expected: false);
    }

    [Fact]
    public async Task Bay_of_another_dealership_is_not_used()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 0);
        await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 1);

        await AssertTimeIsFreeAsync(scenario, expected: false);
    }

    private async Task AssertTimeIsFreeAsync(Scenario scenario, bool expected)
    {
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();

        var availability = await (await client.GetAsync(
            $"/api/v1/dealerships/{scenario.DealershipId}/availability?serviceTypeId={scenario.ServiceA}&date=2027-01-04",
            Cancellation)).ReadJsonAsync();
        var listed = availability.GetProperty("times").EnumerateArray()
            .Any(time => time.GetProperty("startTime").GetString() == "2027-01-04T09:00:00+00:00");
        var booking = await scenario.BookAsync(client, Nine, vehicle: 1);

        Assert.Equal(expected, listed);
        if (expected)
        {
            Assert.Equal(HttpStatusCode.Created, booking.StatusCode);
        }
        else
        {
            await booking.HasProblemAsync(HttpStatusCode.Conflict, "no_capacity");
        }
    }

    private async Task ExecuteAsync(string sql, Scenario scenario, params NpgsqlParameter[] extra)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("dealership", scenario.DealershipId);
        command.Parameters.AddWithValue("serviceA", scenario.ServiceA);
        if (scenario.Technicians.Count > 0)
        {
            command.Parameters.AddWithValue("technician", scenario.Technicians[0]);
        }

        if (scenario.ServiceBays.Count > 0)
        {
            command.Parameters.AddWithValue("bay", scenario.ServiceBays[0]);
        }

        command.Parameters.AddWithValue("vehicle", scenario.Vehicles[0]);
        command.Parameters.AddRange(extra);
        await command.ExecuteNonQueryAsync(Cancellation);
    }
}
