using System.Net;
using Npgsql;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

/// <summary>Simultaneous requests through the real API. Each request uses a different vehicle unless stated.</summary>
public class ConcurrencyTests(PostgresFixture postgres)
{
    private const string Nine = "2027-01-04T09:00:00Z";

    [Fact]
    public async Task Twenty_requests_for_one_place_book_exactly_one()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 1, serviceBays: 1);

        var statuses = await BookAtOnceAsync(scenario, Enumerable.Range(0, 20).Select(vehicle => (Nine, vehicle)));

        await AssertBookedAsync(scenario, statuses, expected: 1);
    }

    [Fact]
    public async Task Ten_requests_for_ten_places_all_book()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 10, serviceBays: 10);

        var statuses = await BookAtOnceAsync(scenario, Enumerable.Range(0, 10).Select(vehicle => (Nine, vehicle)));

        await AssertBookedAsync(scenario, statuses, expected: 10);
    }

    [Fact]
    public async Task Twenty_requests_for_ten_places_book_exactly_ten()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 10, serviceBays: 10);

        var statuses = await BookAtOnceAsync(scenario, Enumerable.Range(0, 20).Select(vehicle => (Nine, vehicle)));

        await AssertBookedAsync(scenario, statuses, expected: 10);
    }

    [Fact]
    public async Task Different_service_types_sharing_technicians_book_up_to_capacity()
    {
        var scenario = await Scenario.CreateAsync(postgres, technicians: 4, serviceBays: 4);

        var statuses = await BookAtOnceAsync(
            scenario,
            Enumerable.Range(0, 12).Select(vehicle => (Nine, vehicle)),
            vehicle => vehicle % 2 == 0 ? scenario.ServiceA : scenario.ServiceB);

        await AssertBookedAsync(scenario, statuses, expected: 4);
    }

    [Fact]
    public async Task Overlapping_start_times_book_up_to_capacity()
    {
        // 09:00-10:00 and 09:30-10:30 overlap, so three places in total, not three at each time.
        var scenario = await Scenario.CreateAsync(postgres, technicians: 3, serviceBays: 3);

        var statuses = await BookAtOnceAsync(
            scenario, Enumerable.Range(0, 16).Select(vehicle => (vehicle % 2 == 0 ? Nine : "2027-01-04T09:30:00Z", vehicle)));

        await AssertBookedAsync(scenario, statuses, expected: 3);
    }

    [Fact]
    public async Task Same_vehicle_at_two_dealerships_books_exactly_once()
    {
        var here = await Scenario.CreateAsync(postgres, technicians: 5, serviceBays: 5);
        var elsewhere = await Scenario.CreateAsync(postgres, technicians: 5, serviceBays: 5);
        var vehicle = here.Vehicles[0];
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(request =>
            (request % 2 == 0 ? here : elsewhere).BookAsync(client, Nine, vehicleId: vehicle)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        foreach (var refused in responses.Where(response => response.StatusCode != HttpStatusCode.Created))
        {
            await refused.HasProblemAsync(HttpStatusCode.Conflict, "vehicle_already_booked");
        }
    }

    private async Task<HttpResponseMessage[]> BookAtOnceAsync(
        Scenario scenario, IEnumerable<(string Start, int Vehicle)> requests, Func<int, Guid>? serviceType = null)
    {
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();
        using var start = new SemaphoreSlim(0);

        var tasks = requests.Select(async request =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await scenario.BookAsync(client, request.Start, request.Vehicle, serviceType?.Invoke(request.Vehicle));
        }).ToList();
        start.Release(tasks.Count); // Release them together, so that they really compete.

        return await Task.WhenAll(tasks);
    }

    private async Task AssertBookedAsync(Scenario scenario, HttpResponseMessage[] responses, int expected)
    {
        Assert.Equal(expected, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        foreach (var refused in responses.Where(response => response.StatusCode != HttpStatusCode.Created))
        {
            await refused.HasProblemAsync(HttpStatusCode.Conflict, "no_capacity");
        }

        await using var connection = await postgres.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM appointments WHERE dealership_id = $1 AND status = 'Confirmed'", connection)
        {
            Parameters = { new() { Value = scenario.DealershipId } },
        };
        Assert.Equal(expected, (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
    }
}
