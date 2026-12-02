using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace UnifiedServiceScheduler.Application.Telemetry;

/// <summary>Spans and metrics from section 9 of the design. Ids only: never names, contact details or VINs.</summary>
public static class SchedulerTelemetry
{
    public const string Name = "UnifiedServiceScheduler";

    public static readonly ActivitySource ActivitySource = new(Name);

    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> Bookings =
        Meter.CreateCounter<long>("scheduler.bookings", description: "Booking requests, by outcome.");

    public static readonly Histogram<double> BookingDuration =
        Meter.CreateHistogram<double>("scheduler.booking.duration", "s", "Time to answer a booking request.");

    public static readonly Histogram<double> LockWait =
        Meter.CreateHistogram<double>("scheduler.booking.lock_wait", "s", "Time waiting for the dealership-and-day lock.");

    public static readonly Counter<long> Retries =
        Meter.CreateCounter<long>("scheduler.booking.retries", description: "Booking attempts run again, by reason.");

    public static readonly Counter<long> ConstraintViolations = Meter.CreateCounter<long>(
        "scheduler.constraint_violations",
        description: "Overlaps refused by the database. Technician or bay means something wrote without the lock.");
}
