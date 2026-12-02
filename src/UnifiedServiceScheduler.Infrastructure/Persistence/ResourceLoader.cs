using Microsoft.EntityFrameworkCore;
using UnifiedServiceScheduler.Domain.Appointments;
using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

internal static class ResourceLoader
{
    /// <summary>Active technicians and bays, and every confirmed appointment in the day. Separate statements, so
    /// that each one sees everything committed before it started.</summary>
    public static async Task<ResourceSchedule> LoadAsync(
        SchedulerDbContext db, Guid dealershipId, TimeRange day, CancellationToken cancellationToken)
    {
        var technicians = await db.Technicians
            .Where(technician => technician.DealershipId == dealershipId && technician.IsActive)
            .Select(technician => new
            {
                technician.Id,
                SkillIds = db.TechnicianSkills
                    .Where(link => link.TechnicianId == technician.Id)
                    .Select(link => link.SkillId)
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var bays = await db.ServiceBays
            .Where(bay => bay.DealershipId == dealershipId && bay.IsActive)
            .Select(bay => new ServiceBay(bay.Id, bay.Name))
            .ToListAsync(cancellationToken);

        var bookings = await db.Appointments
            .Where(appointment => appointment.DealershipId == dealershipId
                && appointment.Status == AppointmentStatus.Confirmed
                && appointment.StartUtc < day.End
                && appointment.EndUtc > day.Start)
            .Select(appointment => new { appointment.TechnicianId, appointment.ServiceBayId, appointment.StartUtc, appointment.EndUtc })
            .ToListAsync(cancellationToken);

        return new ResourceSchedule(
            technicians.Select(technician => new Technician(technician.Id, technician.SkillIds.ToHashSet())).ToList(),
            bays,
            bookings.Select(booking => new Booking(
                booking.TechnicianId, booking.ServiceBayId, new TimeRange(booking.StartUtc, booking.EndUtc))).ToList());
    }
}
