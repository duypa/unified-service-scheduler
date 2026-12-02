using UnifiedServiceScheduler.Application.Storage;

namespace UnifiedServiceScheduler.Application.Appointments;

/// <summary>A service advisor's view: every appointment at a dealership on one local date.</summary>
public sealed class ListDealershipAppointments(ISchedulerQueries queries)
{
    /// <returns>Null when the dealership does not exist.</returns>
    public async Task<DealershipDay?> ExecuteAsync(Guid dealershipId, DateOnly date, CancellationToken cancellationToken)
    {
        if (await queries.GetDealershipAsync(dealershipId, cancellationToken) is not { } dealership)
        {
            return null;
        }

        // The whole local day, not only opening hours, so that nothing is hidden if the hours change.
        var appointments = dealership.Calendar.Day(date) is { } day
            ? await queries.GetAppointmentsAsync(dealership, day, cancellationToken)
            : [];

        return new DealershipDay(dealership.TimeZone, appointments);
    }
}
