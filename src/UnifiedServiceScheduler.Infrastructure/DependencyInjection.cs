using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UnifiedServiceScheduler.Infrastructure.Persistence;

namespace UnifiedServiceScheduler.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        // A factory, not a scoped context: each booking attempt needs a new DbContext.
        services.AddDbContextFactory<SchedulerDbContext>(options => options.UseNpgsql(connectionString));

        return services;
    }
}
