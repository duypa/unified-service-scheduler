namespace UnifiedServiceScheduler.Domain.Scheduling;

/// <summary>Opening hours for one weekday, in the dealership's local time.</summary>
public sealed record OpeningHours
{
    public OpeningHours(TimeOnly opensAt, TimeOnly closesAt)
    {
        if (closesAt <= opensAt)
        {
            throw new ArgumentException("Closing time must be after opening time.", nameof(closesAt));
        }

        OpensAt = opensAt;
        ClosesAt = closesAt;
    }

    public TimeOnly OpensAt { get; }

    public TimeOnly ClosesAt { get; }
}
