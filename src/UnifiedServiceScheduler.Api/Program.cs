using UnifiedServiceScheduler.Api.Health;
using UnifiedServiceScheduler.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Scheduler")
    ?? throw new InvalidOperationException("Connection string 'Scheduler' is not configured.");

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddHealth();

var app = builder.Build();

app.MapHealth();

app.Run();
