using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ShippingErp.Shipments.Domain;

namespace ShippingErp.Api.Errors;

internal sealed partial class ApiExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // The client has gone; there is nobody to answer and nothing to alert on.
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        var problem = ToProblem(exception);
        if (problem.Status == StatusCodes.Status500InternalServerError)
        {
            LogUnexpected(exception, httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            LogRejected(httpContext.Request.Method, httpContext.Request.Path, problem.Status, exception.Message);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
        });
    }

    private static ProblemDetails ToProblem(Exception exception) => exception switch
    {
        ShipmentValidationException e => new HttpValidationProblemDetails(e.Errors.ToDictionary())
        {
            Status = StatusCodes.Status400BadRequest,
            Extensions = { [ApiErrorHandling.CodeKey] = e.Code },
        },
        ShipmentNotFoundException e => Problem(StatusCodes.Status404NotFound, "Not found", e),
        InvalidStatusTransitionException e => InvalidTransition(e),
        ShipmentConflictException e => Problem(StatusCodes.Status409Conflict, "Conflict", e),
        BadHttpRequestException e => new ProblemDetails { Status = e.StatusCode },
        _ => new ProblemDetails
        {
            // Deliberately generic: details go to the log, correlated by traceId.
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred.",
            Extensions = { [ApiErrorHandling.CodeKey] = "unexpected_error" },
        },
    };

    private static ProblemDetails InvalidTransition(InvalidStatusTransitionException exception)
    {
        var problem = Problem(StatusCodes.Status409Conflict, "Invalid status transition", exception);
        problem.Extensions["currentStatus"] = exception.CurrentStatus;
        problem.Extensions["allowedStatuses"] = exception.AllowedStatuses;
        return problem;
    }

    private static ProblemDetails Problem(int status, string title, ShipmentException exception) => new()
    {
        Status = status,
        Title = title,
        Detail = exception.Message,
        Extensions = { [ApiErrorHandling.CodeKey] = exception.Code },
    };

    [LoggerMessage(LogLevel.Error, "Unexpected error handling {Method} {Path}")]
    private partial void LogUnexpected(Exception exception, string method, string path);

    [LoggerMessage(LogLevel.Information, "Rejected {Method} {Path} with {StatusCode}: {Reason}")]
    private partial void LogRejected(string method, string path, int? statusCode, string reason);
}
