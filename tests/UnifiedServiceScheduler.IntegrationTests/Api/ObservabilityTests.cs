using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using UnifiedServiceScheduler.Application.Telemetry;
using UnifiedServiceScheduler.IntegrationTests.Fixtures;

namespace UnifiedServiceScheduler.IntegrationTests.Api;

public class ObservabilityTests(PostgresFixture postgres)
{
    private const string Nine = "2027-01-04T09:00:00Z";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Logs_contain_no_customer_name_or_vin()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        var (name, vin) = await RenameOwnerAsync(scenario, "Isabella Hartley");
        var logs = new CapturedLogs();
        await using var api = new ApiFactory(postgres.ConnectionString).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddLogging(logging => logging
                .AddProvider(logs)
                .SetMinimumLevel(LogLevel.Trace))));
        var client = api.CreateClient();

        await scenario.BookAsync(client, Nine, vehicle: 0);                     // booked
        await scenario.BookAsync(client, Nine, vehicle: 0);                     // same vehicle: conflict in the database
        await scenario.BookAsync(client, Nine, vehicle: 1);                     // no capacity
        await client.GetAsync($"/api/v1/dealerships/{scenario.DealershipId}/availability?serviceTypeId={scenario.ServiceA}&date=2027-01-04", Cancellation);

        Assert.Contains(logs.Entries, entry => entry.Contains("booked after 1 attempt(s)", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(name, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(logs.Entries, entry => entry.Contains(vin, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Booking_span_and_metrics_record_the_outcome()
    {
        var scenario = await Scenario.CreateAsync(postgres, 1, 1);
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == SchedulerTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var bookings = new ConcurrentQueue<string>();
        using var meters = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == SchedulerTelemetry.Name)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        meters.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
        {
            if (instrument.Name == "scheduler.bookings")
            {
                foreach (var tag in tags)
                {
                    bookings.Enqueue($"{tag.Key}={tag.Value}");
                }
            }
        });
        meters.Start();
        await using var api = new ApiFactory(postgres.ConnectionString);
        var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.Created, (await scenario.BookAsync(client, Nine, vehicle: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await scenario.BookAsync(client, Nine, vehicle: 1)).StatusCode);

        var mine = spans.Where(span => Equals(span.GetTagItem("scheduler.dealership_id"), scenario.DealershipId)).ToList();
        Assert.Equal(["booked", "no_capacity"], mine.Select(span => span.GetTagItem("scheduler.outcome")));
        Assert.All(mine, span =>
        {
            Assert.Equal("BookAppointment", span.DisplayName);
            Assert.Equal(1, span.GetTagItem("scheduler.attempts"));
            Assert.IsType<double>(span.GetTagItem("scheduler.lock_wait_ms"));
        });
        Assert.Contains("outcome=booked", bookings);
        Assert.Contains("outcome=no_capacity", bookings);
    }

    private async Task<(string Name, string Vin)> RenameOwnerAsync(Scenario scenario, string name)
    {
        await using var connection = await postgres.OpenConnectionAsync(Cancellation);
        await using var command = new NpgsqlCommand(
            """
            WITH vehicle AS (SELECT customer_id, vin FROM vehicles WHERE id = $2),
                 renamed AS (UPDATE customers SET name = $1 WHERE id = (SELECT customer_id FROM vehicle))
            SELECT vin FROM vehicle
            """,
            connection)
        {
            Parameters = { new() { Value = name }, new() { Value = scenario.Vehicles[0] } },
        };

        return (name, (string)(await command.ExecuteScalarAsync(Cancellation))!);
    }
}
