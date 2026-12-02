using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Domain.Scheduling;
using UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

internal static class AppointmentMapping
{
    public static AppointmentEntity ToEntity(AppointmentDetails appointment) => new()
    {
        Id = appointment.Id,
        DealershipId = appointment.DealershipId,
        CustomerId = appointment.CustomerId,
        VehicleId = appointment.VehicleId,
        ServiceTypeId = appointment.ServiceTypeId,
        TechnicianId = appointment.TechnicianId,
        ServiceBayId = appointment.ServiceBayId,
        StartUtc = appointment.Period.Start, // TimeRange holds UTC, the only offset Npgsql accepts.
        EndUtc = appointment.Period.End,
        Status = appointment.Status,
        CreatedUtc = appointment.CreatedUtc.ToUniversalTime(),
    };

    public static AppointmentDetails ToDetails(AppointmentEntity row, TimeZoneInfo timeZone) => new(
        row.Id,
        row.DealershipId,
        row.CustomerId,
        row.VehicleId,
        row.ServiceTypeId,
        row.TechnicianId,
        row.ServiceBayId,
        new TimeRange(row.StartUtc, row.EndUtc),
        row.Status,
        row.CreatedUtc,
        timeZone);
}
