using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.HttpResults;
using UnifiedServiceScheduler.Api.Contracts;
using UnifiedServiceScheduler.Api.Errors;
using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Application.Storage;

namespace UnifiedServiceScheduler.Api.Endpoints;

internal static partial class AppointmentEndpoints
{
    public static void MapAppointments(this IEndpointRouteBuilder api)
    {
        var appointments = api.MapGroup("/appointments").WithTags("Appointments");

        appointments.MapPost("/", Book)
            .WithName("BookAppointment")
            .WithDescription("Confirms only if a qualified technician and a service bay are free for the whole service.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        appointments.MapGet("/{appointmentId:guid}", Get).WithName("GetAppointment");
    }

    private static async Task<Results<Created<AppointmentResponse>, ProblemHttpResult>> Book(
        BookAppointmentRequest request, BookAppointment useCase, CancellationToken cancellationToken)
    {
        if (request is not { DealershipId: { } dealershipId, VehicleId: { } vehicleId, ServiceTypeId: { } serviceTypeId })
        {
            return Problems.InvalidRequest("dealershipId, vehicleId, serviceTypeId and startTime are required.");
        }

        if (!TryParseInstant(request.StartTime, out var startTime))
        {
            return Problems.InvalidRequest(
                "startTime must be an ISO 8601 date and time with an offset, for example 2027-01-04T09:00:00Z.");
        }

        var result = await useCase.ExecuteAsync(
            new BookingRequest(dealershipId, vehicleId, serviceTypeId, startTime), cancellationToken);

        return result.Appointment is { } appointment
            ? TypedResults.Created($"/api/v1/appointments/{appointment.Id}", ToResponse(appointment))
            : Problems.For(result.Error!.Value);
    }

    private static async Task<Results<Ok<AppointmentResponse>, ProblemHttpResult>> Get(
        Guid appointmentId, ISchedulerQueries queries, CancellationToken cancellationToken) =>
        await queries.GetAppointmentAsync(appointmentId, cancellationToken) is { } appointment
            ? TypedResults.Ok(ToResponse(appointment))
            : Problems.NotFound("Appointment not found.");

    internal static AppointmentResponse ToResponse(AppointmentDetails appointment) => new(
        appointment.Id,
        appointment.DealershipId,
        appointment.CustomerId,
        appointment.VehicleId,
        appointment.ServiceTypeId,
        appointment.TechnicianId,
        appointment.ServiceBayId,
        TimeZoneInfo.ConvertTime(appointment.Period.Start, appointment.TimeZone),
        TimeZoneInfo.ConvertTime(appointment.Period.End, appointment.TimeZone),
        appointment.Status.ToString());

    // Without an offset, a time would be read in the server's own time zone and could book the wrong hour.
    private static bool TryParseInstant(string? value, out DateTimeOffset instant)
    {
        instant = default;
        return value is not null
            && IsoWithOffset().IsMatch(value)
            && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out instant);
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?(Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex IsoWithOffset();
}
