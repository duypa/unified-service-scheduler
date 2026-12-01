using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Domain.Resources;

/// <summary>A period when a technician and a bay are already taken.</summary>
public sealed record Booking(Guid TechnicianId, Guid ServiceBayId, TimeRange Period);
