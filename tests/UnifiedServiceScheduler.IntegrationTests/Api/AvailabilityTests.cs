using System.Net;
using System.Text.Json;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

public class AvailabilityTests(PostgresFixture postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_every_quarter_hour_when_everything_is_free()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var starts = await StartTimesAsync(api.CreateClient(), scenario);

        Assert.Equal(33, starts.Count); // 08:00 to 16:00, so that a 60-minute service ends by 17:00
        Assert.Equal("2027-01-04T08:00:00+00:00", starts[0]);
        Assert.Equal("2027-01-04T16:00:00+00:00", starts[^1]);
    }

    [Fact]
    public async Task Removes_every_time_that_would_overlap_the_last_free_place()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, "2027-01-04T09:00:00Z");

        var starts = await StartTimesAsync(client, scenario);

        Assert.Equal(26, starts.Count);
        Assert.Contains("2027-01-04T08:00:00+00:00", starts); // ends as the booking starts
        Assert.Contains("2027-01-04T10:00:00+00:00", starts); // starts as the booking ends
        Assert.DoesNotContain(starts, start => string.CompareOrdinal(start, "2027-01-04T08:15") >= 0
            && string.CompareOrdinal(start, "2027-01-04T09:45:00+00:00") <= 0);
    }

    [Fact]
    public async Task Keeps_times_while_a_technician_and_a_bay_are_still_free()
    {
        var scenario = await Scenario.CreateAsync(postgres, 2, 2);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, "2027-01-04T09:00:00Z");

        Assert.Equal(33, (await StartTimesAsync(client, scenario)).Count);
    }

    [Fact]
    public async Task Only_lists_times_for_which_a_technician_is_qualified()
    {
        var scenario = await Scenario.CreateAsync(postgres, 2, 2, onlySkillA: 2);
        await using var api = new ApiFactory(postgres.ConnectionString);

        Assert.Empty(await StartTimesAsync(api.CreateClient(), scenario, scenario.ServiceB));
    }

    [Theory]
    [InlineData("America/New_York", "2027-01-04T08:00:00-05:00")]
    [InlineData("Australia/Sydney", "2027-01-04T08:00:00+11:00")]
    public async Task Lists_times_in_the_dealerships_local_time(string timeZone, string firstStart)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1, timeZone: timeZone);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await GetAsync(api.CreateClient(), scenario, scenario.ServiceA, "2027-01-04");
        var body = await response.ReadJsonAsync();

        Assert.Equal(timeZone, body.GetProperty("timeZone").GetString());
        Assert.Equal(firstStart, body.GetProperty("times")[0].GetProperty("startTime").GetString());
    }

    [Fact]
    public async Task Every_listed_time_can_be_booked()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        await scenario.BookAsync(client, "2027-01-04T12:00:00Z", vehicle: 0);

        var starts = await StartTimesAsync(client, scenario);
        var responses = new List<HttpResponseMessage>();
        foreach (var (start, vehicle) in starts.Where(start => start.EndsWith(":00:00+00:00", StringComparison.Ordinal)).Select((start, index) => (start, index + 1)))
        {
            responses.Add(await scenario.BookAsync(client, start, vehicle));
        }

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
    }

    [Fact]
    public async Task Lists_nothing_for_a_date_that_has_passed()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await GetAsync(api.CreateClient(), scenario, scenario.ServiceA, "2026-12-30");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await response.ReadJsonAsync()).GetProperty("times").GetArrayLength());
    }

    [Fact]
    public async Task Unknown_dealership_is_not_found()
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync(
            $"/api/v1/dealerships/{Guid.NewGuid()}/availability?serviceTypeId={Guid.NewGuid()}&date=2027-01-04", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Service_type_of_another_dealership_is_an_unknown_reference()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        var other = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await GetAsync(api.CreateClient(), scenario, other.ServiceA, "2027-01-04");

        await response.HasProblemAsync(HttpStatusCode.UnprocessableEntity, "unknown_reference");
    }

    [Theory]
    [InlineData("serviceTypeId={0}")]
    [InlineData("serviceTypeId={0}&date=04-01-2027x")]
    [InlineData("serviceTypeId={0}&date=4 January")]  // the default parser reads this as 1 January 2004
    [InlineData("serviceTypeId={0}&date=01/04/2027")] // day and month order depends on the reader
    [InlineData("date=2027-01-04")]
    [InlineData("serviceTypeId=abc&date=2027-01-04")]
    public async Task Missing_or_malformed_query_is_an_invalid_request(string query)
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync(
            $"/api/v1/dealerships/{scenario.DealershipId}/availability?{string.Format(query, scenario.ServiceA)}", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.BadRequest, "invalid_request");
    }

    private static async Task<List<string>> StartTimesAsync(HttpClient client, Scenario scenario, Guid? serviceTypeId = null)
    {
        var response = await GetAsync(client, scenario, serviceTypeId ?? scenario.ServiceA, "2027-01-04");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return (await response.ReadJsonAsync()).GetProperty("times").EnumerateArray()
            .Select(time => time.GetProperty("startTime").GetString()!)
            .ToList();
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, Scenario scenario, Guid serviceTypeId, string date) =>
        client.GetAsync(
            $"/api/v1/dealerships/{scenario.DealershipId}/availability?serviceTypeId={serviceTypeId}&date={date}", Cancellation);
}
