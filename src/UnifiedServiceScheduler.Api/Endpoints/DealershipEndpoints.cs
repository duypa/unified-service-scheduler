using Microsoft.AspNetCore.Http.HttpResults;
using UnifiedServiceScheduler.Api.Contracts;
using UnifiedServiceScheduler.Api.Errors;
using UnifiedServiceScheduler.Application.Appointments;
using UnifiedServiceScheduler.Application.Availability;
using UnifiedServiceScheduler.Application.Storage;

namespace UnifiedServiceScheduler.Api.Endpoints;

internal static class DealershipEndpoints
{
    public static void MapDealerships(this IEndpointRouteBuilder api)
    {
        var dealerships = api.MapGroup("/dealerships").WithTags("Dealerships");

        dealerships.MapGet("/", ListDealerships).WithName("ListDealerships");
        dealerships.MapGet("/{dealershipId:guid}/service-types", ListServiceTypes).WithName("ListServiceTypes");
        dealerships.MapGet("/{dealershipId:guid}/availability", GetAvailability)
            .WithName("GetAvailability")
            .WithDescription("Start times on a local date when a qualified technician and a service bay are both free.")
            .ProducesProblem(StatusCodes.Status400BadRequest);
        dealerships.MapGet("/{dealershipId:guid}/appointments", ListAppointments)
            .WithName("ListDealershipAppointments")
            .WithDescription("Appointments with their technician and bay, earliest first: on a local date, or without a date every upcoming one.")
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static async Task<Results<Ok<DealershipAppointmentsResponse>, ProblemHttpResult>> ListAppointments(
        Guid dealershipId, IsoDate? date, ListDealershipAppointments useCase, CancellationToken cancellationToken) =>
        await useCase.ExecuteAsync(dealershipId, date?.Value, cancellationToken) is { } day
            ? TypedResults.Ok(new DealershipAppointmentsResponse(
                dealershipId, date?.Value, day.TimeZone.Id, day.Appointments.Select(AppointmentEndpoints.ToResponse).ToArray()))
            : Problems.NotFound("Dealership not found.");

    private static async Task<Ok<DealershipResponse[]>> ListDealerships(
        ISchedulerQueries queries, CancellationToken cancellationToken)
    {
        var dealerships = await queries.GetDealershipsAsync(cancellationToken);
        return TypedResults.Ok(dealerships.Select(row => new DealershipResponse(row.Id, row.Name, row.TimeZone)).ToArray());
    }

    private static async Task<Results<Ok<ServiceTypeResponse[]>, ProblemHttpResult>> ListServiceTypes(
        Guid dealershipId, ISchedulerQueries queries, CancellationToken cancellationToken)
    {
        if (await queries.GetDealershipAsync(dealershipId, cancellationToken) is null)
        {
            return Problems.NotFound("Dealership not found.");
        }

        var types = await queries.GetServiceTypesAsync(dealershipId, cancellationToken);
        return TypedResults.Ok(types.Select(type => new ServiceTypeResponse(type.Id, type.Name, type.DurationMinutes)).ToArray());
    }

    private static async Task<Results<Ok<AvailabilityResponse>, ProblemHttpResult>> GetAvailability(
        Guid dealershipId, Guid serviceTypeId, IsoDate date, GetAvailability useCase, CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(dealershipId, serviceTypeId, date.Value, cancellationToken);

        return result switch
        {
            { Error: AvailabilityError.DealershipNotFound } => Problems.NotFound("Dealership not found."),
            { Error: AvailabilityError.UnknownServiceType } => Problems.UnknownReference(
                "The service type does not exist or is not offered by this dealership."),
            { Times: { } times } => TypedResults.Ok(new AvailabilityResponse(
                dealershipId,
                serviceTypeId,
                date.Value,
                times.TimeZone.Id,
                times.Periods
                    .Select(period => new AvailableTimeResponse(
                        TimeZoneInfo.ConvertTime(period.Start, times.TimeZone),
                        TimeZoneInfo.ConvertTime(period.End, times.TimeZone)))
                    .ToArray())),
            _ => throw new InvalidOperationException("Availability result has neither times nor an error."),
        };
    }
}
