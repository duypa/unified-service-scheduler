using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Storage;

public sealed record DealershipSchedule(Guid Id, TimeZoneInfo TimeZone, DealershipCalendar Calendar);
