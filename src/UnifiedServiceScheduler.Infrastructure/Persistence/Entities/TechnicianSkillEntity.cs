namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class TechnicianSkillEntity
{
    public required Guid TechnicianId { get; init; }

    public required Guid SkillId { get; init; }
}
