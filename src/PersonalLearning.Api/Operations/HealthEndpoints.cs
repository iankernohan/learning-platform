using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.Api.Operations;

internal sealed record HealthStatusResponse(string Status);

internal static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", () => TypedResults.Ok(new HealthStatusResponse("ok")))
            .AllowAnonymous();

        endpoints.MapGet("/health/ready", CheckReadinessAsync)
            .AllowAnonymous()
            .Produces<HealthStatusResponse>(StatusCodes.Status200OK)
            .Produces<HealthStatusResponse>(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }

    private static async Task<IResult> CheckReadinessAsync(
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        HealthCheckSettings settings,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);

        try
        {
            var dbContext = serviceProvider.GetRequiredService<LearningDbContext>();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(settings.ReadinessTimeout);

            var canConnect = await dbContext.Database.CanConnectAsync(timeoutCts.Token);
            if (canConnect)
            {
                return TypedResults.Ok(new HealthStatusResponse("ready"));
            }

            OperationalLogging.LogReadinessUnavailable(
                logger,
                "/health/ready",
                StatusCodes.Status503ServiceUnavailable,
                "DatabaseUnreachable",
                "None");
            return UnavailableResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            OperationalLogging.LogReadinessUnavailable(
                logger,
                "/health/ready",
                StatusCodes.Status503ServiceUnavailable,
                "TimedOut",
                exception.GetType().Name);
            return UnavailableResult();
        }
        catch (InvalidOperationException exception)
            when (string.IsNullOrWhiteSpace(configuration.GetConnectionString("PersonalLearning")))
        {
            OperationalLogging.LogReadinessUnavailable(
                logger,
                "/health/ready",
                StatusCodes.Status503ServiceUnavailable,
                "NotConfigured",
                exception.GetType().Name);
            return UnavailableResult();
        }
        catch (Exception exception)
        {
            OperationalLogging.LogReadinessUnavailable(
                logger,
                "/health/ready",
                StatusCodes.Status503ServiceUnavailable,
                "CheckFailed",
                exception.GetType().Name);
            return UnavailableResult();
        }
    }

    private static IResult UnavailableResult() =>
        TypedResults.Json(
            new HealthStatusResponse("unavailable"),
            statusCode: StatusCodes.Status503ServiceUnavailable);
}
