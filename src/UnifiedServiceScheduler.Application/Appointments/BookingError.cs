namespace UnifiedServiceScheduler.Application.Appointments;

public enum BookingError
{
    /// <summary>The dealership, vehicle or service type does not exist, or the service type is offered elsewhere.</summary>
    UnknownReference,
    StartInPast,
    StartTooFarAhead,
    StartNotOnGrid,
    OutsideOpeningHours,

    /// <summary>No qualified technician and bay are both free for the whole period.</summary>
    NoCapacity,

    /// <summary>The vehicle has another appointment at this time, possibly at another dealership.</summary>
    VehicleAlreadyBooked,

    /// <summary>Too many simultaneous requests: worth trying again.</summary>
    Busy,
}
