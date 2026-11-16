using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Api.ReviewSessions;

public static class ReviewSessionEndpoints
{
    public static RouteGroupBuilder MapReviewSessions(this RouteGroupBuilder api)
    {
        var sessions = api.MapGroup("/review-sessions");
        sessions.MapPost("/daily", StartOrResumeDailyAsync);
        sessions.MapGet("/{sessionId:guid}", GetAsync);
        return api;
    }

    private static async Task<IResult> StartOrResumeDailyAsync(
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var session = await service.StartOrResumeDailyAsync(timeProvider.GetUtcNow(), cancellationToken);
        return session is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(ToResponse(session));
    }

    private static async Task<IResult> GetAsync(
        Guid sessionId,
        ReviewSessionService service,
        CancellationToken cancellationToken)
    {
        var session = await service.GetAsync(sessionId, cancellationToken);
        return session is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(session));
    }

    private static ReviewSessionResponse ToResponse(ReviewSession session)
    {
        var orderedItems = session.Items.OrderBy(item => item.Order).ToArray();
        var current = session.CompletedAt is null &&
                      session.CurrentItemIndex >= 0 &&
                      session.CurrentItemIndex < orderedItems.Length
            ? orderedItems[session.CurrentItemIndex]
            : null;
        var currentItem = current is null
            ? null
            : new ReviewSessionCurrentItemResponse(
                current.RetrievalItemId,
                current.Prompt,
                current.ExerciseType.ToString(),
                current.IsNew,
                current.Order);
        return new ReviewSessionResponse(
            session.Id,
            session.StartedAt,
            currentItem,
            new ReviewSessionProgressResponse(
                current is null ? null : current.Order + 1,
                orderedItems.Count(item => item.CompletedAt is not null),
                orderedItems.Length));
    }
}
