namespace UnifiedServiceScheduler.Domain.Resources;

public sealed record Technician(Guid Id, IReadOnlySet<Guid> SkillIds);
