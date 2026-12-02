using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Domain.Resources;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Storage;

/// <summary>
/// One booking attempt in one transaction. Disposing without saving rolls back.
/// Methods throw <see cref="StorageException"/> for the failures that booking handles.
/// </summary>
public interface IBookingSession : IAsyncDisposable
{
    /// <summary>Waits for the dealership-and-day lock, then reads the current resources and bookings.</summary>
    Task<ResourceSchedule> LockAndLoadAsync(
        Guid dealershipId, DateOnly localDate, TimeRange day, CancellationToken cancellationToken);

    /// <summary>Inserts the appointment and commits.</summary>
    Task SaveAsync(AppointmentDetails appointment, CancellationToken cancellationToken);
}
