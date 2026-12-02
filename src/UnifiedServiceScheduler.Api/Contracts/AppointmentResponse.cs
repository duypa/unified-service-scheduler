namespace UnifiedServiceScheduler.Api.Contracts;

/// <summary>Times use the dealership's local offset.</summary>
public sealed record AppointmentResponse(
    Guid Id,
    Guid DealershipId,
    Guid CustomerId,
    Guid VehicleId,
    Guid ServiceTypeId,
    Guid TechnicianId,
    Guid ServiceBayId,
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    string Status);
