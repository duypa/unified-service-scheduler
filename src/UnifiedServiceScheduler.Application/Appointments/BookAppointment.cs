using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Domain.Appointments;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Appointments;

/// <summary>Confirms an appointment only if a qualified technician and a bay are free for the whole period.</summary>
public sealed class BookAppointment(ISchedulerQueries queries, IBookingSessionFactory sessions, TimeProvider time)
{
    public const int MaxAttempts = 3;

    public async Task<BookingResult> ExecuteAsync(BookingRequest request, CancellationToken cancellationToken)
    {
        var dealership = await queries.GetDealershipAsync(request.DealershipId, cancellationToken);
        var serviceType = await queries.GetServiceTypeAsync(request.DealershipId, request.ServiceTypeId, cancellationToken);
        var customerId = await queries.GetVehicleOwnerAsync(request.VehicleId, cancellationToken);
        if (dealership is null || serviceType is null || customerId is null)
        {
            return BookingResult.Refused(BookingError.UnknownReference);
        }

        // Rules that need no lock are checked first, so that invalid requests never wait for it.
        var rules = new StartTimeRules(dealership.Calendar, BookingPolicy.Default);
        if (rules.Check(request.StartTime, serviceType.Duration, time.GetUtcNow()) is { } broken)
        {
            return BookingResult.Refused(ToBookingError(broken));
        }

        var attempt = new Attempt(
            dealership, serviceType, customerId.Value, request,
            new TimeRange(request.StartTime, request.StartTime + serviceType.Duration));
        var retriedConflict = false;

        for (var number = 1; ; number++)
        {
            try
            {
                return await TryBookAsync(attempt, cancellationToken);
            }
            catch (StorageException exception) when (exception.Failure == StorageFailure.Transient && number < MaxAttempts)
            {
                // Deadlock or serialization failure: nothing was saved, so run again.
            }
            catch (StorageException exception) when (
                exception.Failure is StorageFailure.TechnicianTaken or StorageFailure.ServiceBayTaken
                && !retriedConflict && number < MaxAttempts)
            {
                // Something booked without the lock. Once more from the start, with fresh data.
                retriedConflict = true;
            }
            catch (StorageException exception) when (exception.Failure != StorageFailure.Unavailable)
            {
                // A lost connection is not caught: during commit, the booking may or may not have been saved.
                return BookingResult.Refused(
                    exception.Failure == StorageFailure.VehicleTaken ? BookingError.VehicleAlreadyBooked : BookingError.Busy);
            }
        }
    }

    private async Task<BookingResult> TryBookAsync(Attempt attempt, CancellationToken cancellationToken)
    {
        var calendar = attempt.Dealership.Calendar;
        var localDate = calendar.LocalDate(attempt.Period.Start);
        var day = calendar.OpeningWindow(localDate)!; // Open, because the start time passed the rules.

        await using var session = await sessions.BeginAsync(cancellationToken);
        var schedule = await session.LockAndLoadAsync(attempt.Dealership.Id, localDate, day, cancellationToken);

        if (schedule.Assign(attempt.Period, attempt.ServiceType.RequiredSkillId) is not { } assignment)
        {
            return BookingResult.Refused(BookingError.NoCapacity);
        }

        var now = time.GetUtcNow();
        var appointment = new AppointmentDetails(
            Guid.CreateVersion7(now),
            attempt.Dealership.Id,
            attempt.CustomerId,
            attempt.Request.VehicleId,
            attempt.ServiceType.Id,
            assignment.TechnicianId,
            assignment.ServiceBayId,
            attempt.Period,
            AppointmentStatus.Confirmed,
            now,
            attempt.Dealership.TimeZone);
        await session.SaveAsync(appointment, cancellationToken);

        return BookingResult.Booked(appointment);
    }

    private static BookingError ToBookingError(StartTimeError error) => error switch
    {
        StartTimeError.InPast => BookingError.StartInPast,
        StartTimeError.TooFarAhead => BookingError.StartTooFarAhead,
        StartTimeError.NotOnGrid => BookingError.StartNotOnGrid,
        StartTimeError.OutsideOpeningHours => BookingError.OutsideOpeningHours,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    private sealed record Attempt(
        DealershipSchedule Dealership,
        ServiceTypeDetails ServiceType,
        Guid CustomerId,
        BookingRequest Request,
        TimeRange Period);
}
