namespace UnifiedServiceScheduler.Application.Appointments;

public sealed record DealershipDay(TimeZoneInfo TimeZone, IReadOnlyList<AppointmentDetails> Appointments);
