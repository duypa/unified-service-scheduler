namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class SkillEntity
{
    public required Guid Id { get; init; }

    public required string Code { get; init; }
}
