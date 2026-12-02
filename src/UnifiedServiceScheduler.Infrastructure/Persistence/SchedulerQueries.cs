using Microsoft.EntityFrameworkCore;
using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

internal sealed class SchedulerQueries(IDbContextFactory<SchedulerDbContext> contextFactory) : ISchedulerQueries
{
    public async Task<IReadOnlyList<DealershipSummary>> GetDealershipsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Dealerships
            .OrderBy(dealership => dealership.Name)
            .ThenBy(dealership => dealership.Id)
            .Select(dealership => new DealershipSummary(dealership.Id, dealership.Name, dealership.TimeZone))
            .ToListAsync(cancellationToken);
    }

    public async Task<DealershipSchedule?> GetDealershipAsync(Guid dealershipId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var timeZoneId = await db.Dealerships
            .Where(dealership => dealership.Id == dealershipId)
            .Select(dealership => dealership.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);
        if (timeZoneId is null)
        {
            return null;
        }

        var hours = await db.OpeningHours
            .Where(row => row.DealershipId == dealershipId)
            .ToDictionaryAsync(row => row.DayOfWeek, row => new OpeningHours(row.OpensAt, row.ClosesAt), cancellationToken);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

        return new DealershipSchedule(dealershipId, timeZone, new DealershipCalendar(timeZone, hours));
    }

    public async Task<IReadOnlyList<ServiceTypeDetails>> GetServiceTypesAsync(
        Guid dealershipId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ServiceTypes
            .Where(type => type.DealershipId == dealershipId)
            .OrderBy(type => type.Name)
            .ThenBy(type => type.Id)
            .Select(type => new ServiceTypeDetails(type.Id, type.Name, type.DurationMinutes, type.RequiredSkillId))
            .ToListAsync(cancellationToken);
    }

    public async Task<ServiceTypeDetails?> GetServiceTypeAsync(
        Guid dealershipId, Guid serviceTypeId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ServiceTypes
            .Where(type => type.Id == serviceTypeId && type.DealershipId == dealershipId)
            .Select(type => new ServiceTypeDetails(type.Id, type.Name, type.DurationMinutes, type.RequiredSkillId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Guid?> GetVehicleOwnerAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Vehicles
            .Where(vehicle => vehicle.Id == vehicleId)
            .Select(vehicle => (Guid?)vehicle.CustomerId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ResourceSchedule> GetResourcesAsync(
        Guid dealershipId, TimeRange day, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ResourceLoader.LoadAsync(db, dealershipId, day, cancellationToken);
    }

    public async Task<AppointmentDetails?> GetAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.Appointments
            .Where(appointment => appointment.Id == appointmentId)
            .Join(db.Dealerships, appointment => appointment.DealershipId, dealership => dealership.Id,
                (appointment, dealership) => new { Appointment = appointment, dealership.TimeZone })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : AppointmentMapping.ToDetails(row.Appointment, TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone));
    }

    public async Task<IReadOnlyList<AppointmentDetails>> GetAppointmentsAsync(
        DealershipSchedule dealership, TimeRange period, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Appointments
            .Where(appointment => appointment.DealershipId == dealership.Id
                && appointment.StartUtc >= period.Start
                && appointment.StartUtc < period.End)
            .OrderBy(appointment => appointment.StartUtc)
            .ThenBy(appointment => appointment.Id)
            .ToListAsync(cancellationToken);

        return rows.Select(row => AppointmentMapping.ToDetails(row, dealership.TimeZone)).ToList();
    }
}
