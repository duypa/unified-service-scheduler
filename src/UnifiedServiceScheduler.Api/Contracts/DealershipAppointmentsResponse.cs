namespace UnifiedServiceScheduler.Api.Contracts;

public sealed record DealershipAppointmentsResponse(
    Guid DealershipId, DateOnly? Date, string TimeZone, IReadOnlyList<AppointmentResponse> Appointments);
