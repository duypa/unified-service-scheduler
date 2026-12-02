namespace UnifiedServiceScheduler.Application.Storage;

public sealed record ServiceTypeDetails(Guid Id, string Name, int DurationMinutes, Guid RequiredSkillId)
{
    public TimeSpan Duration => TimeSpan.FromMinutes(DurationMinutes);
}
