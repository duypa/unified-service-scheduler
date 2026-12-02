namespace UnifiedServiceScheduler.Api.Contracts;

/// <param name="StartTime">ISO 8601 with an offset, for example 2027-01-04T09:00:00Z or 2027-01-04T09:00:00-05:00.</param>
public sealed record BookAppointmentRequest(Guid? DealershipId, Guid? VehicleId, Guid? ServiceTypeId, string? StartTime);
