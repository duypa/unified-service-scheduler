using Microsoft.AspNetCore.Http.HttpResults;
using UnifiedServiceScheduler.Application.Appointments;

namespace UnifiedServiceScheduler.Api.Errors;

/// <summary>RFC 9457 Problem Details with the stable codes in section 7 of the design.</summary>
internal static class Problems
{
    public static ProblemHttpResult InvalidRequest(string detail) =>
        Create(StatusCodes.Status400BadRequest, "invalid_request", detail);

    public static ProblemHttpResult NotFound(string detail) =>
        Create(StatusCodes.Status404NotFound, "not_found", detail);

    public static ProblemHttpResult UnknownReference(string detail) =>
        Create(StatusCodes.Status422UnprocessableEntity, "unknown_reference", detail);

    public static ProblemHttpResult For(BookingError error) => error switch
    {
        BookingError.UnknownReference => UnknownReference(
            "The dealership, vehicle or service type does not exist, or the service type is not offered by this dealership."),
        BookingError.StartInPast => Create(422, "start_in_past", "The start time has passed."),
        BookingError.StartTooFarAhead => Create(422, "start_too_far_ahead", "Appointments can be booked up to 90 days ahead."),
        BookingError.StartNotOnGrid => Create(422, "start_not_on_grid", "Appointments start every 15 minutes."),
        BookingError.OutsideOpeningHours => Create(
            422, "outside_opening_hours", "The service must start and finish within the dealership's opening hours."),
        BookingError.NoCapacity => Create(
            409, "no_capacity", "No qualified technician and service bay are both free for this time. Choose another time."),
        BookingError.VehicleAlreadyBooked => Create(
            409, "vehicle_already_booked", "This vehicle already has an appointment at this time."),
        BookingError.Busy => Create(503, "booking_busy", "Too many bookings at the same moment. Please try again."),
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    public static ProblemHttpResult Create(int status, string code, string detail) =>
        TypedResults.Problem(detail, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });

    /// <summary>Adds a code to problems written by the framework, such as a body that is not valid JSON.</summary>
    public static void AddDefaultCode(ProblemDetailsContext context)
    {
        var code = context.ProblemDetails.Status switch
        {
            StatusCodes.Status400BadRequest => "invalid_request",
            StatusCodes.Status404NotFound => "not_found",
            _ => null,
        };

        if (code is not null)
        {
            context.ProblemDetails.Extensions.TryAdd("code", code);
        }
    }
}
