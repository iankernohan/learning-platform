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
                cancellationToken);
            return TypedResults.Ok(ToResponse(preferences));
        }
        catch (InvalidReviewPreferencesException)
        {
            return TypedResults.BadRequest(new
            {
                message = $"Target duration must be {ReviewPreferencesService.MinimumTargetDurationMinutes}-{ReviewPreferencesService.MaximumTargetDurationMinutes} minutes, due items {ReviewPreferencesService.MinimumDueItemsPerSession}-{ReviewPreferencesService.MaximumDueItemsPerSession}, new items {ReviewPreferencesService.MinimumNewItemsPerUtcDay}-{ReviewPreferencesService.MaximumNewItemsPerUtcDay}, and desired retention 70%-99%."
            });
        }
    }

    private static ReviewPreferencesResponse ToResponse(ReviewPreferencesRecord preferences) =>
        new(
            preferences.TargetDurationMinutes,
            preferences.MaximumDueItemsPerSession,
            preferences.MaximumNewItemsPerUtcDay,
            preferences.DesiredRetention);
}

public sealed record UpdateReviewPreferencesRequest(
    int TargetDurationMinutes,
    int MaximumDueItemsPerSession,
    int MaximumNewItemsPerUtcDay,
    double DesiredRetention);

public sealed record ReviewPreferencesResponse(
    int TargetDurationMinutes,
    int MaximumDueItemsPerSession,
    int MaximumNewItemsPerUtcDay,
    double DesiredRetention);
