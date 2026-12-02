namespace UnifiedServiceScheduler.Api.Contracts;

public sealed record ServiceTypeResponse(Guid Id, string Name, int DurationMinutes);
