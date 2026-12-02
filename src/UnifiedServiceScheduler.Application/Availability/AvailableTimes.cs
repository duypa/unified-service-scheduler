using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Availability;

public sealed record AvailableTimes(TimeZoneInfo TimeZone, IReadOnlyList<TimeRange> Periods);
