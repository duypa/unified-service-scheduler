using System.Net;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

public class DealershipTests(PostgresFixture postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_dealerships_with_their_time_zones()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1, timeZone: "America/New_York");
        await using var api = new ApiFactory(postgres.ConnectionString);

        var body = await (await api.CreateClient().GetAsync("/api/v1/dealerships", Cancellation)).ReadJsonAsync();

        var dealership = Assert.Single(body.EnumerateArray(), row => row.GetProperty("id").GetGuid() == scenario.DealershipId);
        Assert.Equal("America/New_York", dealership.GetProperty("timeZone").GetString());
    }

    [Fact]
    public async Task Lists_service_types_by_name_with_their_duration()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync($"/api/v1/dealerships/{scenario.DealershipId}/service-types", Cancellation);
        var types = (await response.ReadJsonAsync()).EnumerateArray().ToList();

        Assert.Equal([scenario.ServiceA, scenario.ServiceB], types.Select(type => type.GetProperty("id").GetGuid()));
        Assert.Equal(["Service A", "Service B"], types.Select(type => type.GetProperty("name").GetString()));
        Assert.All(types, type => Assert.Equal(60, type.GetProperty("durationMinutes").GetInt32()));
    }

    [Fact]
    public async Task Service_types_of_an_unknown_dealership_are_not_found()
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync($"/api/v1/dealerships/{Guid.NewGuid()}/service-types", Cancellation);

        await response.HasProblemAsync(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Publishes_the_contract_and_swagger_ui()
    {
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();

        var contract = await (await client.GetAsync("/openapi/v1.json", Cancellation)).ReadJsonAsync();
        var swagger = await client.GetAsync("/swagger/index.html", Cancellation);

        var paths = contract.GetProperty("paths").EnumerateObject().Select(path => path.Name).ToList();
        Assert.Equal(
            [
                "/api/v1/appointments",
                "/api/v1/appointments/{appointmentId}",
                "/api/v1/dealerships",
                "/api/v1/dealerships/{dealershipId}/appointments",
                "/api/v1/dealerships/{dealershipId}/availability",
                "/api/v1/dealerships/{dealershipId}/service-types",
            ],
            paths.Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
    }
}
