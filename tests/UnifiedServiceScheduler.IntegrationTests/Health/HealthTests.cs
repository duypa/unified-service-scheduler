using System.Net;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Health;

public class HealthTests(PostgresFixture postgres)
{
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Returns_200_when_the_database_is_available(string path)
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync(path, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/health/ready", HttpStatusCode.ServiceUnavailable)]
    public async Task Only_ready_fails_when_the_database_is_unavailable(string path, HttpStatusCode expected)
    {
        await using var api = new ApiFactory(UnreachableDatabase);

        var response = await api.CreateClient().GetAsync(path, Cancellation);

        Assert.Equal(expected, response.StatusCode);
    }
}
