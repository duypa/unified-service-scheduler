namespace UnifiedServiceScheduler.Domain.Scheduling;

public enum StartTimeError
{
    InPast,
    TooFarAhead,
    NotOnGrid,
    OutsideOpeningHours,
}
