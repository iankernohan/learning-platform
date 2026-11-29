using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace PersonalLearning.Api.Operations;

internal sealed class SanitizedExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILoggerFactory loggerFactory) : IExceptionHandler
{
    private readonly ILogger _logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var endpoint = httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint
            ?? httpContext.GetEndpoint();
        var route = endpoint is RouteEndpoint routeEndpoint
            ? routeEndpoint.RoutePattern.RawText ?? "unknown"
            : "unmatched";

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            OperationalLogging.LogRequestCanceled(
                _logger,
                StatusCodes.Status499ClientClosedRequest,
                httpContext.Request.Method,
                route,
                httpContext.TraceIdentifier);
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        OperationalLogging.LogUnhandledException(
            _logger,
            "UnhandledException",
            StatusCodes.Status500InternalServerError,
            httpContext.Request.Method,
            route,
            exception.GetType().Name,
            httpContext.TraceIdentifier);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An error occurred while processing your request.",
            Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1"
        };

        var written = await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails
        });

        if (!written)
        {
            await Results.Problem(
                title: problemDetails.Title,
                statusCode: problemDetails.Status,
                type: problemDetails.Type).ExecuteAsync(httpContext);
        }

        return true;
    }
}
