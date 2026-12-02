using UnifiedServiceScheduler.Api.Endpoints;
using UnifiedServiceScheduler.Api.Errors;
using UnifiedServiceScheduler.Api.Health;
using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Application.Availability;
using UnifiedServiceScheduler.Infrastructure;
using UnifiedServiceScheduler.Infrastructure.Persistence.Seeding;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Scheduler")
    ?? throw new InvalidOperationException("Connection string 'Scheduler' is not configured.");

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GetAvailability>();
builder.Services.AddSingleton<BookAppointment>();

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = Problems.AddDefaultCode);
builder.Services.AddExceptionHandler<DatabaseUnavailableHandler>();
// Bad input gets the same Problem Details answer in every environment, instead of an exception page.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddOpenApi();
builder.Services.AddHealth();

var app = builder.Build();

// A separate step, so that several API instances never migrate at the same time.
if (args is ["migrate"])
{
    await app.Services.GetRequiredService<DatabaseSetup>().RunAsync();
    return;
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Unified Service Scheduler"));
}

var api = app.MapGroup("/api/v1");
api.MapDealerships();
api.MapAppointments();
app.MapHealth();

app.Run();
