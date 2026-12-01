namespace UnifiedServiceScheduler.Domain.Scheduling;

/// <summary>Decides which start times are allowed, before looking at technicians and bays.</summary>
public sealed class StartTimeRules(DealershipCalendar calendar, BookingPolicy policy)
{
    /// <returns>The first rule that is broken, or null when the start time is allowed.</returns>
    public StartTimeError? Check(DateTimeOffset start, TimeSpan duration, DateTimeOffset now)
    {
        if (start <= now)
        {
            return StartTimeError.InPast;
        }

        var date = calendar.LocalDate(start);
        if (date > LastBookableDate(now))
        {
            return StartTimeError.TooFarAhead;
        }

        if (!IsOnGrid(start))
        {
            return StartTimeError.NotOnGrid;
        }

        var window = calendar.OpeningWindow(date);
        return window is not null && window.Contains(new TimeRange(start, start + duration))
            ? null
            : StartTimeError.OutsideOpeningHours;
    }

    /// <summary>Every allowed period for a service of this duration on a local date, earliest first.</summary>
    public IReadOnlyList<TimeRange> AllowedOn(DateOnly date, TimeSpan duration, DateTimeOffset now)
    {
        var allowed = new List<TimeRange>();

        // Checked before any conversion: dates at the limits of the calendar cannot be converted to UTC.
        if (date < calendar.LocalDate(now) || date > LastBookableDate(now))
        {
            return allowed;
        }

        if (calendar.OpeningWindow(date) is not { } window)
        {
            return allowed;
        }

        for (var start = NextOnGrid(window.Start); start < window.End; start += policy.StartInterval)
        {
            // The same check as a booking request, so a listed time is never refused by these rules.
            if (Check(start, duration, now) is null)
            {
                allowed.Add(new TimeRange(start, start + duration));
            }
        }

        return allowed;
    }

    private DateOnly LastBookableDate(DateTimeOffset now) => calendar.LocalDate(now).AddDays(policy.MaxDaysAhead);

    // Current time-zone offsets are multiples of 15 minutes, so a 15-minute grid is the same in UTC and local time.
    private bool IsOnGrid(DateTimeOffset start) => start.UtcTicks % policy.StartInterval.Ticks == 0;

    private DateTimeOffset NextOnGrid(DateTimeOffset instant)
    {
        var remainder = instant.UtcTicks % policy.StartInterval.Ticks;
        return remainder == 0 ? instant : instant.AddTicks(policy.StartInterval.Ticks - remainder);
    }
}
