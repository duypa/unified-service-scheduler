using UnifiedServiceScheduler.Domain.Appointments;

namespace UnifiedServiceScheduler.Infrastructure.Persistence.Entities;

public sealed class AppointmentEntity
{
    public required Guid Id { get; init; }

    public required Guid DealershipId { get; init; }

    public required Guid CustomerId { get; init; }

    public required Guid VehicleId { get; init; }

    public required Guid ServiceTypeId { get; init; }

    public required Guid TechnicianId { get; init; }

    public required Guid ServiceBayId { get; init; }

    public required DateTimeOffset StartUtc { get; init; }

    public required DateTimeOffset EndUtc { get; init; }

    public required AppointmentStatus Status { get; set; }

    public required DateTimeOffset CreatedUtc { get; init; }

    public DateTimeOffset? CancelledUtc { get; set; }
}
