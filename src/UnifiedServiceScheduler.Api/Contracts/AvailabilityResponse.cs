namespace UnifiedServiceScheduler.Api.Contracts;

public sealed record AvailabilityResponse(
    Guid DealershipId, Guid ServiceTypeId, DateOnly Date, string TimeZone, IReadOnlyList<AvailableTimeResponse> Times);
