using System.Diagnostics;
using Microsoft.Extensions.Logging;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Application.Telemetry;
using UnifiedServiceScheduler.Domain.Appointments;
using UnifiedServiceScheduler.Domain.Scheduling;

namespace UnifiedServiceScheduler.Application.Appointments;

/// <summary>Confirms an appointment only if a qualified technician and a bay are free for the whole period.</summary>
public sealed class BookAppointment(
    ISchedulerQueries queries, IBookingSessionFactory sessions, TimeProvider time, ILogger<BookAppointment> logger)
{
    public const int MaxAttempts = 3;

    public async Task<BookingResult> ExecuteAsync(BookingRequest request, CancellationToken cancellationToken)
    {
        using var activity = SchedulerTelemetry.ActivitySource.StartActivity("BookAppointment");
        activity?.SetTag("scheduler.dealership_id", request.DealershipId);
        var started = time.GetTimestamp();
        var progress = new Progress();
        var outcome = "error";

        try
        {
            var result = await BookAsync(request, progress, cancellationToken);
            outcome = result.Error is { } error ? ToOutcome(error) : "booked";
            return result;
        }
        finally
        {
            var outcomeTag = new KeyValuePair<string, object?>("outcome", outcome);
            SchedulerTelemetry.Bookings.Add(1, outcomeTag);
            SchedulerTelemetry.BookingDuration.Record(time.GetElapsedTime(started).TotalSeconds, outcomeTag);
            activity?.SetTag("scheduler.outcome", outcome);
            activity?.SetTag("scheduler.attempts", progress.Attempts);
            if (outcome is "error" or "busy")
            {
                activity?.SetStatus(ActivityStatusCode.Error);
            }

            logger.LogInformation(
                "Booking at dealership {DealershipId}: {Outcome} after {Attempts} attempt(s)",
                request.DealershipId, outcome, progress.Attempts);
        }
    }

    private async Task<BookingResult> BookAsync(BookingRequest request, Progress progress, CancellationToken cancellationToken)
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

        while (true)
        {
            progress.Attempts++;
            StorageFailure failure;
            try
            {
                return await TryBookAsync(attempt, cancellationToken);
            }
            catch (StorageException exception) when (exception.Failure != StorageFailure.Unavailable)
            {
                // A lost connection is not caught: during commit, the booking may or may not have been saved.
                failure = exception.Failure;
            }

            if (failure is StorageFailure.TechnicianTaken or StorageFailure.ServiceBayTaken or StorageFailure.VehicleTaken)
            {
                SchedulerTelemetry.ConstraintViolations.Add(1, new KeyValuePair<string, object?>("resource", ToResource(failure)));
            }

            if (failure == StorageFailure.Transient && progress.Attempts < MaxAttempts)
            {
                // Deadlock or serialization failure: nothing was saved, so run again.
                SchedulerTelemetry.Retries.Add(1, new KeyValuePair<string, object?>("reason", "transient"));
                continue;
            }

            if (failure is StorageFailure.TechnicianTaken or StorageFailure.ServiceBayTaken
                && !retriedConflict && progress.Attempts < MaxAttempts)
            {
                // Something booked without the lock. Once more from the start, with fresh data.
                logger.LogWarning(
                    "The {Resource} constraint refused a booking at dealership {DealershipId}; something wrote without the lock",
                    ToResource(failure), request.DealershipId);
                SchedulerTelemetry.Retries.Add(1, new KeyValuePair<string, object?>("reason", "conflict"));
                retriedConflict = true;
                continue;
            }

            return BookingResult.Refused(
                failure == StorageFailure.VehicleTaken ? BookingError.VehicleAlreadyBooked : BookingError.Busy);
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

    private static string ToResource(StorageFailure failure) => failure switch
    {
        StorageFailure.TechnicianTaken => "technician",
        StorageFailure.ServiceBayTaken => "service_bay",
        _ => "vehicle",
    };

    private static string ToOutcome(BookingError error) => error switch
    {
        BookingError.NoCapacity => "no_capacity",
        BookingError.VehicleAlreadyBooked => "vehicle_already_booked",
        BookingError.Busy => "busy",
        _ => "invalid",
    };

    private static BookingError ToBookingError(StartTimeError error) => error switch
    {
        StartTimeError.InPast => BookingError.StartInPast,
        StartTimeError.TooFarAhead => BookingError.StartTooFarAhead,
        StartTimeError.NotOnGrid => BookingError.StartNotOnGrid,
        StartTimeError.OutsideOpeningHours => BookingError.OutsideOpeningHours,
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    private sealed class Progress
    {
        public int Attempts { get; set; }
    }

    private sealed record Attempt(
        DealershipSchedule Dealership,
        ServiceTypeDetails ServiceType,
        Guid CustomerId,
        BookingRequest Request,
        TimeRange Period);
}
