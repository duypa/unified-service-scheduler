namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class ServiceTypeEntity
{
    public required Guid Id { get; init; }

    public required Guid DealershipId { get; init; }

    public required string Name { get; init; }

    public required int DurationMinutes { get; init; }

    public required Guid RequiredSkillId { get; init; }
}
