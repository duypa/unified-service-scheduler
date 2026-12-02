using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UnifiedServiceScheduler.Infrastructure.Persistence;
using UnifiedServiceScheduler.Infrastructure.Persistence.Seeding;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Database;

public class DatabaseSetupTests(PostgresFixture postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Adds_the_sample_data_to_an_empty_database()
    {
        await using var services = await postgres.CreateEmptyDatabaseAsync(Cancellation);

        await services.GetRequiredService<DatabaseSetup>().RunAsync(Cancellation);

        await using var db = await CreateDbContextAsync(services);
        var resources = await db.Dealerships
            .OrderBy(dealership => dealership.Name)
            .Select(dealership => new
            {
                dealership.Name,
                dealership.TimeZone,
                Technicians = db.Technicians.Count(technician => technician.DealershipId == dealership.Id),
                Bays = db.ServiceBays.Count(bay => bay.DealershipId == dealership.Id),
                Types = db.ServiceTypes.Count(type => type.DealershipId == dealership.Id),
                OpenDays = db.OpeningHours.Count(hours => hours.DealershipId == dealership.Id),
            })
            .ToListAsync(Cancellation);

        Assert.Equal(
            [
                ("Manchester", "Europe/London", 3, 2, 3, 6),
                ("New York", "America/New_York", 2, 3, 3, 6),
                ("Sydney", "Australia/Sydney", 2, 2, 3, 6),
            ],
            resources.Select(row => (row.Name, row.TimeZone, row.Technicians, row.Bays, row.Types, row.OpenDays)));
        Assert.All(resources, row => TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone));
    }

    [Fact]
    public async Task Every_service_type_has_a_technician_who_can_do_it()
    {
        await using var services = await postgres.CreateEmptyDatabaseAsync(Cancellation);
        await services.GetRequiredService<DatabaseSetup>().RunAsync(Cancellation);

        await using var db = await CreateDbContextAsync(services);
        var withoutTechnician = await db.ServiceTypes
            .Where(type => !db.Technicians.Any(technician =>
                technician.DealershipId == type.DealershipId
                && db.TechnicianSkills.Any(link =>
                    link.TechnicianId == technician.Id && link.SkillId == type.RequiredSkillId)))
            .ToListAsync(Cancellation);

        Assert.Empty(withoutTechnician);
    }

    [Fact]
    public async Task Running_again_keeps_changes_and_adds_nothing()
    {
        await using var services = await postgres.CreateEmptyDatabaseAsync(Cancellation);
        var setup = services.GetRequiredService<DatabaseSetup>();
        await setup.RunAsync(Cancellation);

        await using var db = await CreateDbContextAsync(services);
        await db.Dealerships.Where(row => row.Name == "Sydney")
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, "Sydney Harbour"), Cancellation);
        await db.Vehicles.ExecuteDeleteAsync(Cancellation);

        await setup.RunAsync(Cancellation);

        Assert.Equal(3, await db.Dealerships.CountAsync(Cancellation));
        Assert.True(await db.Dealerships.AnyAsync(row => row.Name == "Sydney Harbour", Cancellation));
        Assert.False(await db.Vehicles.AnyAsync(Cancellation));
    }

    private static Task<SchedulerDbContext> CreateDbContextAsync(IServiceProvider services) =>
        services.GetRequiredService<IDbContextFactory<SchedulerDbContext>>().CreateDbContextAsync(Cancellation);
}
