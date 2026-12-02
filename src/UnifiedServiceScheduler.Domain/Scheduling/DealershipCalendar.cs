namespace UnifiedServiceScheduler.Domain.Scheduling;

/// <summary>Converts a dealership's local opening hours to absolute time. A weekday without hours is closed.</summary>
public sealed class DealershipCalendar(
    TimeZoneInfo timeZone, IReadOnlyDictionary<DayOfWeek, OpeningHours> openingHours)
{
    public DateOnly LocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(ToLocal(instant).DateTime);

    public DateTimeOffset ToLocal(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, timeZone);

    public TimeRange? OpeningWindow(DateOnly date)
    {
        if (!openingHours.TryGetValue(date.DayOfWeek, out var hours))
        {
            return null;
        }

        var opens = ToInstant(date, hours.OpensAt);
        var closes = ToInstant(date, hours.ClosesAt);

        // A clock change can remove a short window completely.
        return closes > opens ? new TimeRange(opens, closes) : null;
    }

    /// <summary>From local midnight to the next local midnight: 23 or 25 hours on a clock-change date.</summary>
    /// <returns>Null for the first and last dates of the calendar, which cannot be converted to UTC.</returns>
    public TimeRange? Day(DateOnly date) =>
        date == DateOnly.MinValue || date >= DateOnly.MaxValue.AddDays(-1)
            ? null
            : new TimeRange(ToInstant(date, TimeOnly.MinValue), ToInstant(date.AddDays(1), TimeOnly.MinValue));

    private DateTimeOffset ToInstant(DateOnly date, TimeOnly time)
    {
        // For a local time that a clock change skips, GetUtcOffset returns the offset from before the change, so
        // the instant falls after the gap. For a local time that happens twice, it returns standard time.
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }
}
