using UnifiedServiceScheduler.Domain.Appointments;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Appointments;

/// <param name="TimeZone">The dealership's time zone, for showing the period in local time.</param>
public sealed record AppointmentDetails(
    Guid Id,
    Guid DealershipId,
    Guid CustomerId,
    Guid VehicleId,
    Guid ServiceTypeId,
    Guid TechnicianId,
    Guid ServiceBayId,
    TimeRange Period,
    AppointmentStatus Status,
    DateTimeOffset CreatedUtc,
    TimeZoneInfo TimeZone);
