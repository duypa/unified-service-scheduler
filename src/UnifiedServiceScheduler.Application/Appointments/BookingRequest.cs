namespace UnifiedServiceScheduler.Application.Appointments;

public sealed record BookingRequest(Guid DealershipId, Guid VehicleId, Guid ServiceTypeId, DateTimeOffset StartTime);
