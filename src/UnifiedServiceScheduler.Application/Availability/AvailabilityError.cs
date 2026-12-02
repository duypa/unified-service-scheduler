namespace UnifiedServiceScheduler.Application.Availability;

public enum AvailabilityError
{
    DealershipNotFound,

    /// <summary>The service type does not exist, or is offered by another dealership.</summary>
    UnknownServiceType,
}
