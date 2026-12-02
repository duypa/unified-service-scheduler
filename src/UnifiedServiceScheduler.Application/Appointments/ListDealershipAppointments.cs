using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Appointments;

/// <summary>A dealership's appointments: one local date, or everything upcoming. Earliest first.</summary>
public sealed class ListDealershipAppointments(ISchedulerQueries queries, TimeProvider time)
{
    /// <param name="date">A local date, or null for every appointment from today to the last bookable day.</param>
    /// <returns>Null when the dealership does not exist.</returns>
    public async Task<DealershipDay?> ExecuteAsync(Guid dealershipId, DateOnly? date, CancellationToken cancellationToken)
    {
        if (await queries.GetDealershipAsync(dealershipId, cancellationToken) is not { } dealership)
        {
            return null;
        }

        // Whole local days, not only opening hours, so that nothing is hidden if the hours change.
        var calendar = dealership.Calendar;
        var today = calendar.LocalDate(time.GetUtcNow());
        var period = date is { } day
            ? calendar.Day(day)
            : Between(calendar.Day(today), calendar.Day(today.AddDays(BookingPolicy.Default.MaxDaysAhead)));

        var appointments = period is null
            ? []
            : await queries.GetAppointmentsAsync(dealership, period, cancellationToken);

        return new DealershipDay(dealership.TimeZone, appointments);
    }

    private static TimeRange? Between(TimeRange? first, TimeRange? last) =>
        first is null || last is null ? null : new TimeRange(first.Start, last.End);
}
