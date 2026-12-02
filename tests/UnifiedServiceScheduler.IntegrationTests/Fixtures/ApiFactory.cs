using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace UnifiedServiceScheduler.IntegrationTests.Fixtures;

/// <summary>The real API in memory, on a real database, with the clock fixed at <see cref="Now"/>.</summary>
public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    /// <summary>Friday 1 January 2027, midnight UTC. Tests book on the following Monday.</summary>
    public static readonly DateTimeOffset Now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Scheduler", connectionString);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTime(Now)));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
