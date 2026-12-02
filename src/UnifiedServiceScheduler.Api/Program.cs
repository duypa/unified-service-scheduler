using UnifiedServiceScheduler.Api.Health;
using UnifiedServiceScheduler.Infrastructure;
using UnifiedServiceScheduler.Infrastructure.Persistence.Seeding;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Scheduler")
    ?? throw new InvalidOperationException("Connection string 'Scheduler' is not configured.");

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddHealth();

var app = builder.Build();

// A separate step, so that several API instances never migrate at the same time.
if (args is ["migrate"])
{
    await app.Services.GetRequiredService<DatabaseSetup>().RunAsync();
    return;
}

app.MapHealth();

app.Run();
