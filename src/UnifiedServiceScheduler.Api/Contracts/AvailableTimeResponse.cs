namespace UnifiedServiceScheduler.Api.Contracts;

/// <summary>Times use the dealership's local offset.</summary>
public sealed record AvailableTimeResponse(DateTimeOffset StartTime, DateTimeOffset EndTime);
