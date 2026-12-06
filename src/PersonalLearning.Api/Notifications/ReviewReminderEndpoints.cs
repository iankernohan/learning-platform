using System.Security.Cryptography;
using System.Text;
using PersonalLearning.Api.Operations;
using PersonalLearning.Application.Notifications;

namespace PersonalLearning.Api.Notifications;

public static class ReviewReminderEndpoints
{
    public const string DispatchSecretHeaderName = "X-Reminder-Dispatch-Secret";

    public static RouteGroupBuilder MapReviewReminders(this RouteGroupBuilder api)
    {
        var reminders = api.MapGroup("/internal/reminders");
        reminders.MapPost("/dispatch", DispatchAsync)
            .AllowAnonymous()
            .Produces<ReviewReminderDispatchResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status503ServiceUnavailable);
        return api;
    }

    private static async Task<IResult> DispatchAsync(
        HttpContext httpContext,
        IConfiguration configuration,
        ReviewReminderDispatchService service,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var configuredSecret = configuration["ReviewReminders:DispatchSecret"];
        var providedSecret = httpContext.Request.Headers[DispatchSecretHeaderName].ToString();

        if (!IsSecretMatch(configuredSecret, providedSecret))
        {
            return TypedResults.Unauthorized();
        }

        try
        {
            var result = await service.DispatchAsync(cancellationToken);
            var logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);
            OperationalLogging.LogReminderDispatchCompleted(
                logger,
                result.OptedInUsersChecked,
                result.SentCount,
                result.SkippedZeroDueCount,
                result.SkippedOutsideWindowCount,
                result.SkippedAlreadyDispatchedCount,
                result.FailedCount,
                result.PushSentCount,
                result.PushPrunedCount,
                result.PushFailedCount);

            return TypedResults.Ok(new ReviewReminderDispatchResponse(
                result.ExecutedAtUtc,
                result.OptedInUsersChecked,
                result.SentCount,
                result.SkippedZeroDueCount,
                result.SkippedOutsideWindowCount,
                result.SkippedAlreadyDispatchedCount,
                result.FailedCount,
                result.PushSentCount,
                result.PushPrunedCount,
                result.PushFailedCount));
        }
        catch (ReviewReminderDeliveryUnavailableException exception)
        {
            return TypedResults.Problem(
                title: "Review reminder delivery unavailable",
                detail: exception.Message,
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static bool IsSecretMatch(string? configuredSecret, string? providedSecret)
    {
        if (string.IsNullOrWhiteSpace(configuredSecret) || string.IsNullOrWhiteSpace(providedSecret))
        {
            return false;
        }

        var expectedBytes = Encoding.UTF8.GetBytes(configuredSecret);
        var actualBytes = Encoding.UTF8.GetBytes(providedSecret);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}

public sealed record ReviewReminderDispatchResponse(
    DateTimeOffset ExecutedAtUtc,
    int OptedInUsersChecked,
    int SentCount,
    int SkippedZeroDueCount,
    int SkippedOutsideWindowCount,
    int SkippedAlreadyDispatchedCount,
    int FailedCount,
    int PushSentCount = 0,
    int PushPrunedCount = 0,
    int PushFailedCount = 0);
