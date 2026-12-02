using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Infrastructure.Persistence;
using UnifiedServiceScheduler.Infrastructure.Persistence.Seeding;

namespace UnifiedServiceScheduler.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        // A factory, not a scoped context: each booking attempt needs a new DbContext.
        services.AddDbContextFactory<SchedulerDbContext>(options => options
            .UseNpgsql(connectionString)
            // Not errors by themselves: conflicts are expected, and any other exception still reaches the caller.
            .ConfigureWarnings(warnings => warnings.Log(
                (RelationalEventId.CommandError, LogLevel.Debug),
                (CoreEventId.SaveChangesFailed, LogLevel.Debug))));
        services.AddSingleton<DatabaseSetup>();
        services.AddSingleton<ISchedulerQueries, SchedulerQueries>();
        services.AddSingleton<IBookingSessionFactory, BookingSessionFactory>();

        return services;
    }
}
