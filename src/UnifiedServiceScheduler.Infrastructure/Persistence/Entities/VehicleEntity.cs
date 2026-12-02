namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class VehicleEntity
{
    public required Guid Id { get; init; }

    public required Guid CustomerId { get; init; }

    public required string Vin { get; init; }
}
