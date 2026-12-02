using System.Net;
using System.Net.Http.Json;
using System.Text;
using Npgsql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

public class BookingTests(PostgresFixture postgres)
{
    private const string Nine = "2027-01-04T09:00:00Z";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Books_an_appointment_and_returns_its_technician_and_bay()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 1);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();

        var response = await scenario.BookAsync(client, Nine);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.ReadJsonAsync();
        var id = body.GetProperty("id").GetGuid();
        Assert.Equal($"/api/v1/appointments/{id}", response.Headers.Location?.OriginalString);
        Assert.Equal(scenario.Technicians[0], body.GetProperty("technicianId").GetGuid());
        Assert.Equal(scenario.ServiceBays[0], body.GetProperty("serviceBayId").GetGuid());
        Assert.Equal(scenario.Vehicles[0], body.GetProperty("vehicleId").GetGuid());
        Assert.Equal("2027-01-04T09:00:00+00:00", body.GetProperty("startTime").GetString());
        Assert.Equal("2027-01-04T10:00:00+00:00", body.GetProperty("endTime").GetString());
        Assert.Equal("Confirmed", body.GetProperty("status").GetString());

        var saved = await client.GetAsync(response.Headers.Location, Cancellation);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(body.ToString(), (await saved.ReadJsonAsync()).ToString());
    }

    [Fact]
    public async Task Accepts_a_start_written_in_local_time_and_answers_in_local_time()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1, timeZone: "Australia/Sydney");
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await scenario.BookAsync(api.CreateClient(), "2027-01-04T09:00:00+11:00");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("2027-01-04T09:00:00+11:00", (await response.ReadJsonAsync()).GetProperty("startTime").GetString());
    }

    [Fact]
    public async Task Refuses_when_only_the_bay_is_missing()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 2, serviceBays: 1);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, Nine, vehicle: 0);

        var response = await scenario.BookAsync(client, Nine, vehicle: 1);

        await response.HasProblemAsync(HttpStatusCode.Conflict, "no_capacity");
    }

    [Fact]
    public async Task Refuses_when_only_the_technician_is_missing()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 2);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, Nine, vehicle: 0);

        var response = await scenario.BookAsync(client, "2027-01-04T09:45:00Z", vehicle: 1);

        await response.HasProblemAsync(HttpStatusCode.Conflict, "no_capacity");
    }

    [Fact]
    public async Task Refuses_when_only_the_qualification_is_missing()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 2, serviceBays: 2, onlySkillA: 2);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await scenario.BookAsync(api.CreateClient(), Nine, serviceTypeId: scenario.ServiceB);

        await response.HasProblemAsync(HttpStatusCode.Conflict, "no_capacity");
    }

    [Fact]
    public async Task Books_the_next_time_after_a_booking_ends()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 1);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, Nine, vehicle: 0);

        var response = await scenario.BookAsync(client, "2027-01-04T10:00:00Z", vehicle: 1);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Refuses_a_vehicle_that_already_has_an_appointment_at_that_time()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 2, serviceBays: 2);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, Nine);

        var response = await scenario.BookAsync(client, "2027-01-04T09:30:00Z");

        await response.HasProblemAsync(HttpStatusCode.Conflict, "vehicle_already_booked");
    }

    [Theory]
    [InlineData("2026-12-31T09:00:00Z", "start_in_past")]
    [InlineData("2027-06-01T09:00:00Z", "start_too_far_ahead")]
    [InlineData("2027-01-04T09:05:00Z", "start_not_on_grid")]
    [InlineData("2027-01-04T07:45:00Z", "outside_opening_hours")]
    [InlineData("2027-01-04T16:15:00Z", "outside_opening_hours")] // would end after closing
    [InlineData("2027-01-03T09:00:00Z", "outside_opening_hours")] // Sunday
    public async Task Refuses_a_start_time_that_breaks_the_rules(string startTime, string code)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await scenario.BookAsync(api.CreateClient(), startTime);

        await response.HasProblemAsync(HttpStatusCode.UnprocessableEntity, code);
    }

    [Theory]
    [InlineData("dealership")]
    [InlineData("vehicle")]
    [InlineData("service type of another dealership")]
    public async Task Refuses_an_unknown_reference(string unknown)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        var other = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().PostAsJsonAsync(
            "/api/v1/appointments",
            new
            {
                dealershipId = unknown == "dealership" ? Guid.NewGuid() : scenario.DealershipId,
                vehicleId = unknown == "vehicle" ? Guid.NewGuid() : scenario.Vehicles[0],
                serviceTypeId = unknown == "service type of another dealership" ? other.ServiceA : scenario.ServiceA,
                startTime = Nine,
            },
            Cancellation);

        await response.HasProblemAsync(HttpStatusCode.UnprocessableEntity, "unknown_reference");
    }

    [Theory]
    [InlineData("2027-01-04T09:00:00")] // no offset: would be read in the server's time zone
    [InlineData("4 January 2027 09:00 +00:00")]
    [InlineData("2027-01-04")]
    [InlineData(null)]
    public async Task Refuses_a_start_time_that_is_missing_or_not_iso_8601_with_an_offset(string? startTime)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await scenario.BookAsync(api.CreateClient(), startTime!);

        await response.HasProblemAsync(HttpStatusCode.BadRequest, "invalid_request");
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"dealershipId": "not-a-guid"}""")]
    [InlineData("""{"startTime": "2027-01-04T09:00:00Z"}""")]
    [InlineData("")]
    public async Task Refuses_a_body_that_is_not_a_valid_request(string json)
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().PostAsync(
            "/api/v1/appointments", new StringContent(json, Encoding.UTF8, "application/json"), Cancellation);

        await response.HasProblemAsync(HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task Answers_busy_when_the_lock_is_held_for_too_long()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        await using var hold = new NpgsqlCommand(
            $"SELECT pg_advisory_xact_lock(hashtextextended('{scenario.DealershipId}|2027-01-04', 0))", connection, transaction);
        await hold.ExecuteNonQueryAsync(Cancellation);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await scenario.BookAsync(api.CreateClient(), Nine);

        await response.HasProblemAsync(HttpStatusCode.ServiceUnavailable, "booking_busy");
    }

    [Fact]
    public async Task Answers_unavailable_when_the_database_cannot_be_reached()
    {
        await using var api = new ApiFactory("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2");

        var response = await api.CreateClient().GetAsync("/api/v1/dealerships", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.ServiceUnavailable, "database_unavailable");
    }

    [Fact]
    public async Task Unknown_appointment_is_not_found()
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync($"/api/v1/appointments/{Guid.NewGuid()}", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.NotFound, "not_found");
    }
}
