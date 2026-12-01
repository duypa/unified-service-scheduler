using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Domain.Resources;

/// <summary>One dealership's active technicians and bays, with every booking on one local day.</summary>
public sealed class ResourceSchedule(
    IReadOnlyCollection<Technician> technicians,
    IReadOnlyCollection<ServiceBay> bays,
    IReadOnlyCollection<Booking> bookings)
{
    /// <summary>
    /// Chooses a qualified technician and a bay that are both free for the whole period.
    /// Technician: fewest skills (keeps specialists free), then least booked that day, then id. Bay: name, then id.
    /// </summary>
    /// <returns>Null when there is no such pair.</returns>
    public Assignment? Assign(TimeRange period, Guid requiredSkillId)
    {
        var overlapping = bookings.Where(booking => booking.Period.Overlaps(period)).ToList();
        var busyTechnicians = overlapping.Select(booking => booking.TechnicianId).ToHashSet();
        var busyBays = overlapping.Select(booking => booking.ServiceBayId).ToHashSet();

        var technician = technicians
            .Where(candidate => candidate.SkillIds.Contains(requiredSkillId) && !busyTechnicians.Contains(candidate.Id))
            .OrderBy(candidate => candidate.SkillIds.Count)
            .ThenBy(candidate => BookedTicks(candidate.Id))
            .ThenBy(candidate => candidate.Id)
            .FirstOrDefault();

        var bay = bays
            .Where(candidate => !busyBays.Contains(candidate.Id))
            .OrderBy(candidate => candidate.Name, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Id)
            .FirstOrDefault();

        return technician is null || bay is null ? null : new Assignment(technician.Id, bay.Id);
    }

    private long BookedTicks(Guid technicianId) => bookings
        .Where(booking => booking.TechnicianId == technicianId)
        .Sum(booking => booking.Period.Duration.Ticks);
}
