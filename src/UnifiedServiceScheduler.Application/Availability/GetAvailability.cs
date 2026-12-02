using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Availability;

/// <summary>Start times on one local date when a qualified technician and a bay are both free.</summary>
public sealed class GetAvailability(ISchedulerQueries queries, TimeProvider time)
{
    public async Task<AvailabilityResult> ExecuteAsync(
        Guid dealershipId, Guid serviceTypeId, DateOnly date, CancellationToken cancellationToken)
    {
        if (await queries.GetDealershipAsync(dealershipId, cancellationToken) is not { } dealership)
        {
            return AvailabilityResult.Refused(AvailabilityError.DealershipNotFound);
        }

        if (await queries.GetServiceTypeAsync(dealershipId, serviceTypeId, cancellationToken) is not { } serviceType)
        {
            return AvailabilityResult.Refused(AvailabilityError.UnknownServiceType);
        }

        // The same rules as a booking request, so that a listed time is never refused by them.
        var allowed = new StartTimeRules(dealership.Calendar, BookingPolicy.Default)
            .AllowedOn(date, serviceType.Duration, time.GetUtcNow());
        if (allowed.Count == 0)
        {
            return AvailabilityResult.Found(new AvailableTimes(dealership.TimeZone, []));
        }

        var day = dealership.Calendar.OpeningWindow(date)!; // Open, because some times are allowed.
        var schedule = await queries.GetResourcesAsync(dealershipId, day, cancellationToken);

        var free = allowed.Where(period => schedule.Assign(period, serviceType.RequiredSkillId) is not null).ToList();
        return AvailabilityResult.Found(new AvailableTimes(dealership.TimeZone, free));
    }
}
