namespace UnifiedServiceScheduler.Application.Availability;

public sealed record AvailabilityResult
{
    private AvailabilityResult(AvailableTimes? times, AvailabilityError? error)
    {
        Times = times;
        Error = error;
    }

    public AvailableTimes? Times { get; }

    public AvailabilityError? Error { get; }

    public static AvailabilityResult Found(AvailableTimes times) => new(times, null);

    public static AvailabilityResult Refused(AvailabilityError error) => new(null, error);
}
