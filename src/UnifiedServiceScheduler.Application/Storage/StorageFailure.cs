namespace UnifiedServiceScheduler.Application.Storage;

/// <summary>Database failures that the booking rules react to. Anything else is an unexpected error.</summary>
public enum StorageFailure
{
    /// <summary>Another appointment has the technician. The lock should prevent this.</summary>
    TechnicianTaken,

    /// <summary>Another appointment has the bay. The lock should prevent this.</summary>
    ServiceBayTaken,

    /// <summary>The vehicle already has an appointment at this time, possibly at another dealership.</summary>
    VehicleTaken,

    /// <summary>Deadlock or serialization failure: safe to run again in a new transaction.</summary>
    Transient,

    /// <summary>Waited too long for a lock.</summary>
    LockTimeout,

    /// <summary>The database cannot be reached, or the connection was lost.</summary>
    Unavailable,
}
