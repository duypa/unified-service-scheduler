using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Storage;

/// <summary>Reads without a lock. Results can be slightly out of date, so booking checks again.</summary>
public interface ISchedulerQueries
{
    Task<IReadOnlyList<DealershipSummary>> GetDealershipsAsync(CancellationToken cancellationToken);

    Task<DealershipSchedule?> GetDealershipAsync(Guid dealershipId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceTypeDetails>> GetServiceTypesAsync(Guid dealershipId, CancellationToken cancellationToken);

    /// <returns>Null when the service type does not exist at this dealership.</returns>
    Task<ServiceTypeDetails?> GetServiceTypeAsync(
        Guid dealershipId, Guid serviceTypeId, CancellationToken cancellationToken);

    /// <returns>The customer who owns the vehicle, or null when the vehicle does not exist.</returns>
    Task<Guid?> GetVehicleOwnerAsync(Guid vehicleId, CancellationToken cancellationToken);

    /// <param name="day">The opening hours of one local day.</param>
    Task<ResourceSchedule> GetResourcesAsync(Guid dealershipId, TimeRange day, CancellationToken cancellationToken);

    Task<AppointmentDetails?> GetAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken);

    /// <summary>Appointments of every status that start within the period, earliest first.</summary>
    Task<IReadOnlyList<AppointmentDetails>> GetAppointmentsAsync(
        DealershipSchedule dealership, TimeRange period, CancellationToken cancellationToken);
}
