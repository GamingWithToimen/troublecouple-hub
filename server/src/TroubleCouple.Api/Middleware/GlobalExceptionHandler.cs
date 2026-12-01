using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Common;

namespace TroubleCouple.Api.Middleware;

/// <summary>
/// Turns any unhandled exception into an RFC 7807 problem (api.md §1). The response never carries exception
/// types, messages or stack traces; the trace id links it to the server log entry that does.
/// </summary>
public sealed partial class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // A domain rule names its field, so it becomes the same 400 as a request validation error.
        if (exception is TroubleCouple.Domain.Common.DomainValidationException domain)
        {
            exception = new ValidationException(new Dictionary<string, string[]> { [domain.Field] = [domain.Message] });
        }

        if (exception is ValidationException validation)
        {
            // Field errors keep the field names so the SPA can show each message under its field.
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new HttpValidationProblemDetails(validation.Errors.ToDictionary(e => e.Key, e => e.Value))
                {
                    Status = StatusCodes.Status400BadRequest,
                    Type = "/errors/validation",
                    Title = "Check the highlighted fields",
                },
            });
        }

        var (status, type) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "/errors/not-found"),
            ConflictException or TroubleCouple.Domain.Common.DomainConflictException => (StatusCodes.Status409Conflict, "/errors/conflict"),
            PreconditionFailedException => (StatusCodes.Status412PreconditionFailed, "/errors/changed"),
            _ => (0, string.Empty),
        };
        if (status != 0)
        {
            // Expected outcomes with a message written for people; safe to show.
            httpContext.Response.StatusCode = status;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails { Status = status, Type = type, Title = exception.Message },
            });
        }

        LogUnhandled(logger, exception, httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Type = "/errors/internal",
                Title = "Something went wrong on our side",
                Detail = "The error has been logged. Try again in a moment.",
            },
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Method} {Path}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path);
}
