namespace UnifiedServiceScheduler.Domain.Scheduling;

/// <param name="StartInterval">Appointments start on multiples of this interval, for example every 15 minutes.</param>
/// <param name="MaxDaysAhead">How many days after today, in local dates, can be booked.</param>
public sealed record BookingPolicy(TimeSpan StartInterval, int MaxDaysAhead)
{
    public static BookingPolicy Default { get; } = new(TimeSpan.FromMinutes(15), MaxDaysAhead: 90);
}
