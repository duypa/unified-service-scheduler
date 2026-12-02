namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class DealershipEntity
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    /// <summary>IANA name, such as Europe/London.</summary>
    public required string TimeZone { get; init; }
}
