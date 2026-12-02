using System.Net;
using System.Text.Json;
using Npgsql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

public class DealershipAppointmentsTests(PostgresFixture postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_the_days_appointments_earliest_first_with_technician_and_bay()
    {
        var scenario = await Scenario.CreateAsync(postgres, 2, 2);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        var later = await (await scenario.BookAsync(client, "2027-01-04T11:00:00Z", vehicle: 0)).ReadJsonAsync();
        var first = await (await scenario.BookAsync(client, "2027-01-04T09:00:00Z", vehicle: 1)).ReadJsonAsync();
        var second = await (await scenario.BookAsync(client, "2027-01-04T09:00:00Z", vehicle: 2)).ReadJsonAsync();

        var body = await ListAsync(client, scenario.DealershipId, "2027-01-04");

        Assert.Equal("Europe/London", body.GetProperty("timeZone").GetString());
        var listed = body.GetProperty("appointments").EnumerateArray().ToList();
        Assert.Equal(3, listed.Count);
        Assert.Equal(later.ToString(), listed[2].ToString()); // the same fields as GET by id
        Assert.Equal( // both at 09:00, so in either order
            new[] { first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid() }.Order(),
            listed.Take(2).Select(row => row.GetProperty("id").GetGuid()).Order());
        Assert.NotEqual(listed[0].GetProperty("technicianId").GetGuid(), listed[1].GetProperty("technicianId").GetGuid());
        Assert.NotEqual(listed[0].GetProperty("serviceBayId").GetGuid(), listed[1].GetProperty("serviceBayId").GetGuid());
    }

    [Fact]
    public async Task Leaves_out_other_days_and_other_dealerships()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        var other = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, "2027-01-04T09:00:00Z", vehicle: 0);
        await scenario.BookAsync(client, "2027-01-05T09:00:00Z", vehicle: 1);
        await other.BookAsync(client, "2027-01-04T09:00:00Z", vehicle: 0);

        var listed = (await ListAsync(client, scenario.DealershipId, "2027-01-04")).GetProperty("appointments");

        Assert.Equal(1, listed.GetArrayLength());
        Assert.Equal("2027-01-04T09:00:00+00:00", listed[0].GetProperty("startTime").GetString());
    }

    [Fact]
    public async Task Uses_the_dealerships_local_date()
    {
        // 08:00 on 4 January in Sydney is 21:00 UTC on 3 January.
        var scenario = await Scenario.CreateAsync(postgres, 1, 1, timeZone: "Australia/Sydney");
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, "2027-01-04T08:00:00+11:00");

        var fourth = (await ListAsync(client, scenario.DealershipId, "2027-01-04")).GetProperty("appointments");
        var third = (await ListAsync(client, scenario.DealershipId, "2027-01-03")).GetProperty("appointments");

        Assert.Equal("2027-01-04T08:00:00+11:00", Assert.Single(fourth.EnumerateArray()).GetProperty("startTime").GetString());
        Assert.Equal(0, third.GetArrayLength());
    }

    [Fact]
    public async Task Lists_by_start_time_from_local_midnight_to_the_next()
    {
        // Inserted directly: the API never books at midnight, but the day's limits must still be right.
        // Ids run in the opposite order to start times, so that ordering by id would fail.
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using (var connection = await postgres.OpenConnectionAsync(Cancellation))
        {
            var row = await RowAsync(connection, scenario);
            foreach (var (id, start) in new[]
            {
                ("00000000-0000-0000-0000-000000000005", "2027-01-03T23:45:00Z"), // previous day
                ("00000000-0000-0000-0000-000000000004", "2027-01-04T00:00:00Z"), // first moment of the day
                ("00000000-0000-0000-0000-000000000003", "2027-01-04T09:00:00Z"),
                ("00000000-0000-0000-0000-000000000002", "2027-01-04T23:45:00Z"), // last start of the day
                ("00000000-0000-0000-0000-000000000001", "2027-01-05T00:00:00Z"), // next day
            })
            {
                var at = DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
                await (row with { Id = Guid.Parse(id), Start = at, End = at.AddMinutes(15) }).InsertAsync(connection, Cancellation);
            }
        }

        await using var api = new ApiFactory(postgres.ConnectionString);
        var listed = (await ListAsync(api.CreateClient(), scenario.DealershipId, "2027-01-04")).GetProperty("appointments");

        Assert.Equal(
            ["2027-01-04T00:00:00+00:00", "2027-01-04T09:00:00+00:00", "2027-01-04T23:45:00+00:00"],
            listed.EnumerateArray().Select(appointment => appointment.GetProperty("startTime").GetString()));
    }

    [Fact]
    public async Task Shows_cancelled_appointments_with_their_status()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using (var connection = await postgres.OpenConnectionAsync(Cancellation))
        {
            var cancelled = await RowAsync(connection, scenario) with
            {
                Status = "Cancelled",
                CancelledAt = new DateTime(2027, 1, 3, 0, 0, 0, DateTimeKind.Utc),
            };
            await cancelled.InsertAsync(connection, Cancellation);
        }

        await using var api = new ApiFactory(postgres.ConnectionString);
        var listed = (await ListAsync(api.CreateClient(), scenario.DealershipId, "2027-01-04")).GetProperty("appointments");

        Assert.Equal("Cancelled", Assert.Single(listed.EnumerateArray()).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("9999-12-31")]
    public async Task Lists_nothing_for_dates_at_the_limits_of_the_calendar(string date)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1, timeZone: "Australia/Sydney");
        await using var api = new ApiFactory(postgres.ConnectionString);

        var listed = (await ListAsync(api.CreateClient(), scenario.DealershipId, date)).GetProperty("appointments");

        Assert.Equal(0, listed.GetArrayLength());
    }

    [Fact]
    public async Task Unknown_dealership_is_not_found()
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync($"/api/v1/dealerships/{Guid.NewGuid()}/appointments?date=2027-01-04", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Without_a_date_lists_every_upcoming_appointment()
    {
        // The test clock is 1 January 2027, midnight UTC. Bookings can be made up to 1 April.
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using (var connection = await postgres.OpenConnectionAsync(Cancellation))
        {
            var row = await RowAsync(connection, scenario);
            // London is on summer time by 1 April, so its last local minute is 22:45-23:00 UTC.
            foreach (var start in new[] { "2026-12-31T23:45:00Z", "2027-01-01T00:00:00Z", "2027-04-01T22:45:00Z", "2027-04-01T23:00:00Z" })
            {
                var at = DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
                await (row with { Start = at, End = at.AddMinutes(15) }).InsertAsync(connection, Cancellation);
            }
        }

        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, "2027-01-05T09:00:00Z", vehicle: 1);
        await scenario.BookAsync(client, "2027-01-04T09:00:00Z", vehicle: 2);

        var response = await client.GetAsync($"/api/v1/dealerships/{scenario.DealershipId}/appointments", Cancellation);
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("date").ValueKind);
        Assert.Equal(
            [
                "2027-01-01T00:00:00+00:00", // from the start of today
                "2027-01-04T09:00:00+00:00",
                "2027-01-05T09:00:00+00:00",
                "2027-04-01T23:45:00+01:00", // to the end of the last bookable day
            ],
            body.GetProperty("appointments").EnumerateArray().Select(appointment => appointment.GetProperty("startTime").GetString()));
    }

    [Fact]
    public async Task Without_a_date_starts_at_local_midnight_not_now()
    {
        // The test clock reads 19:00 on 31 December in New York. A 10:00 appointment that day is still listed.
        var scenario = await Scenario.CreateAsync(postgres, 1, 1, timeZone: "America/New_York");
        await using (var connection = await postgres.OpenConnectionAsync(Cancellation))
        {
            var row = await RowAsync(connection, scenario);
            foreach (var start in new[] { "2026-12-31T04:45:00Z", "2026-12-31T15:00:00Z" }) // 23:45 the day before; 10:00 today
            {
                var at = DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
                await (row with { Start = at, End = at.AddMinutes(15) }).InsertAsync(connection, Cancellation);
            }
        }

        await using var api = new ApiFactory(postgres.ConnectionString);
        var body = await (await api.CreateClient().GetAsync(
            $"/api/v1/dealerships/{scenario.DealershipId}/appointments", Cancellation)).ReadJsonAsync();

        Assert.Equal(
            ["2026-12-31T10:00:00-05:00"],
            body.GetProperty("appointments").EnumerateArray().Select(appointment => appointment.GetProperty("startTime").GetString()));
    }

    [Theory]
    [InlineData("?date=4 January")]
    [InlineData("?date=2027-13-01")]
    public async Task Malformed_date_is_an_invalid_request(string query)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync($"/api/v1/dealerships/{scenario.DealershipId}/appointments{query}", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.BadRequest, "invalid_request");
    }

    /// <summary>A row for the scenario's first technician, bay and vehicle, owned by its real customer.</summary>
    private static async Task<AppointmentRow> RowAsync(NpgsqlConnection connection, Scenario scenario)
    {
        await using var owner = new NpgsqlCommand("SELECT customer_id FROM vehicles WHERE id = $1", connection)
        {
            Parameters = { new() { Value = scenario.Vehicles[0] } },
        };
        var customerId = (Guid)(await owner.ExecuteScalarAsync(Cancellation))!;

        return new AppointmentRow(
            scenario.DealershipId, customerId, scenario.Vehicles[0], scenario.ServiceA, scenario.Technicians[0], scenario.ServiceBays[0]);
    }

    private static async Task<JsonElement> ListAsync(HttpClient client, Guid dealershipId, string date)
    {
        var response = await client.GetAsync($"/api/v1/dealerships/{dealershipId}/appointments?date={date}", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadJsonAsync();
    }
}
