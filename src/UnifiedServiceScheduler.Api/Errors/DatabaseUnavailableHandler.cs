using Microsoft.AspNetCore.Diagnostics;
using UnifiedServiceScheduler.Application.Storage;
using UnifiedServiceScheduler.Infrastructure.Persistence;

namespace UnifiedServiceScheduler.Api.Errors;

/// <summary>Answers 503 instead of 500 when the database cannot be reached. Other errors stay 500.</summary>
internal sealed class DatabaseUnavailableHandler(IProblemDetailsService problemDetails, ILogger<DatabaseUnavailableHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (PostgresFailures.Classify(exception) != StorageFailure.Unavailable)
        {
            return false;
        }

        logger.LogWarning(exception, "The database is unavailable.");
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Detail = "The service is temporarily unavailable. Please try again.",
                Extensions = { ["code"] = "database_unavailable" },
            },
        });
    }
}
