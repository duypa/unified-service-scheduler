using Npgsql;
using UnifiedServiceScheduler.Application.Storage;

namespace UnifiedServiceScheduler.Infrastructure.Persistence;

/// <summary>Translates PostgreSQL errors by SQLSTATE and constraint name.</summary>
public static class PostgresFailures
{
    /// <returns>Null when the error is not one that the booking rules expect.</returns>
    public static StorageFailure? Classify(Exception exception)
    {
        // EF Core wraps database errors, sometimes more than once.
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case PostgresException postgres:
                    return Classify(postgres.SqlState, postgres.ConstraintName);
                case NpgsqlException:
                    return StorageFailure.Unavailable;
            }
        }

        return null;
    }

    private static StorageFailure? Classify(string sqlState, string? constraintName) =>
        (sqlState, constraintName) switch
        {
            (PostgresErrorCodes.ExclusionViolation, "ex_appointments_technician") => StorageFailure.TechnicianTaken,
            (PostgresErrorCodes.ExclusionViolation, "ex_appointments_service_bay") => StorageFailure.ServiceBayTaken,
            (PostgresErrorCodes.ExclusionViolation, "ex_appointments_vehicle") => StorageFailure.VehicleTaken,
            (PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure, _) => StorageFailure.Transient,
            (PostgresErrorCodes.LockNotAvailable, _) => StorageFailure.LockTimeout,
            (PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown or PostgresErrorCodes.CannotConnectNow
                or PostgresErrorCodes.TooManyConnections, _) => StorageFailure.Unavailable,
            _ => null,
        };
}
