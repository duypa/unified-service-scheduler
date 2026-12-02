namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class CustomerEntity
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }
}
