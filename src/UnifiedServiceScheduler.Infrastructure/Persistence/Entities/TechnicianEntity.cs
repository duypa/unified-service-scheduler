namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class TechnicianEntity
{
    public required Guid Id { get; init; }

    public required Guid DealershipId { get; init; }

    public required string Name { get; init; }

    public required bool IsActive { get; init; }
}
