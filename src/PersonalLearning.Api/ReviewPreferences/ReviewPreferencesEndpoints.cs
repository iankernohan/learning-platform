using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Api.ReviewPreferences;

public static class ReviewPreferencesEndpoints
{
    public static RouteGroupBuilder MapReviewPreferences(this RouteGroupBuilder api)
    {
        var preferences = api.MapGroup("/review-preferences");
        preferences.MapGet("", GetAsync)
            .Produces<ReviewPreferencesResponse>(StatusCodes.Status200OK);
        preferences.MapPut("", UpdateAsync)
            .Produces<ReviewPreferencesResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
        return api;
    }

    private static async Task<IResult> GetAsync(
        ReviewPreferencesService service,
        CancellationToken cancellationToken)
    {
        var preferences = await service.GetAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(preferences));
    }

    private static async Task<IResult> UpdateAsync(
        UpdateReviewPreferencesRequest? request,
        ReviewPreferencesService service,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return TypedResults.BadRequest(new { message = "A complete review-preferences object is required." });
        }

        try
        {
            var preferences = await service.UpdateAsync(
                request.TargetDurationMinutes,
                request.MaximumDueItemsPerSession,
                request.MaximumNewItemsPerUtcDay,
                request.DesiredRetention,
                request.EmailRemindersEnabled,
                request.ReminderEmail,
                request.ReminderTimeZone,
                request.ReminderHourLocal,
                cancellationToken,
                request.PushRemindersEnabled);
            return TypedResults.Ok(ToResponse(preferences));
        }
        catch (InvalidReviewPreferencesException exception)
        {
            return TypedResults.BadRequest(new
            {
                message = exception.Message == "Review preferences are outside the supported ranges."
                    ? $"Target duration must be {ReviewPreferencesService.MinimumTargetDurationMinutes}-{ReviewPreferencesService.MaximumTargetDurationMinutes} minutes, due items {ReviewPreferencesService.MinimumDueItemsPerSession}-{ReviewPreferencesService.MaximumDueItemsPerSession}, new items {ReviewPreferencesService.MinimumNewItemsPerUtcDay}-{ReviewPreferencesService.MaximumNewItemsPerUtcDay}, desired retention 70%-99%, and reminder hour {ReviewPreferencesService.MinimumReminderHourLocal}-{ReviewPreferencesService.MaximumReminderHourLocal}."
                    : exception.Message
            });
        }
    }

    private static ReviewPreferencesResponse ToResponse(ReviewPreferencesRecord preferences) =>
        new(
            preferences.TargetDurationMinutes,
            preferences.MaximumDueItemsPerSession,
            preferences.MaximumNewItemsPerUtcDay,
            preferences.DesiredRetention,
            preferences.EmailRemindersEnabled,
            preferences.ReminderEmail,
            preferences.ReminderTimeZone,
            preferences.ReminderHourLocal,
            preferences.PushRemindersEnabled);
}

public sealed record UpdateReviewPreferencesRequest(
    int TargetDurationMinutes,
    int MaximumDueItemsPerSession,
    int MaximumNewItemsPerUtcDay,
    double DesiredRetention,
    bool EmailRemindersEnabled = false,
    string? ReminderEmail = null,
    string? ReminderTimeZone = ReviewPreferencesRecord.DefaultReminderTimeZone,
    int ReminderHourLocal = ReviewPreferencesRecord.DefaultReminderHourLocal,
    bool PushRemindersEnabled = false);

public sealed record ReviewPreferencesResponse(
    int TargetDurationMinutes,
    int MaximumDueItemsPerSession,
    int MaximumNewItemsPerUtcDay,
    double DesiredRetention,
    bool EmailRemindersEnabled,
    string? ReminderEmail,
    string ReminderTimeZone,
    int ReminderHourLocal,
    bool PushRemindersEnabled);
