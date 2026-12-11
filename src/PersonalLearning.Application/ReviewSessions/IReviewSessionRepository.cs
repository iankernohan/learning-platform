using PersonalLearning.Domain.ReviewSessions;
using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Application.ReviewSessions;

public sealed record ReviewSessionLaunchScope(
    Guid? ConceptId = null,
    bool IncludeEarlyNew = false);

public interface IReviewSessionRepository
{
    Task<ReviewSelectionContext> GetSelectionContextAsync(
        string userId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<ReviewSession?> StartOrResumeAsync(
        string userId,
        DateTimeOffset now,
        Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems,
        CancellationToken cancellationToken,
        ReviewSessionLaunchScope? scope = null);

    Task<ReviewSession?> EndAsync(
        Guid sessionId,
        string userId,
        DateTimeOffset endedAt,
        CancellationToken cancellationToken);

    Task<ReviewSession?> GetByIdAndUserAsync(
        Guid sessionId,
        string userId,
        CancellationToken cancellationToken);

    Task<ReviewAnswerContext?> GetCurrentAnswerContextAsync(
        Guid sessionId,
        string userId,
        CancellationToken cancellationToken);

    Task<bool> SaveEvaluationAsync(
        Guid sessionId,
        string userId,
        Guid sessionItemId,
        string answer,
        string? followUpAnswer,
        string evaluationJson,
        CancellationToken cancellationToken,
        string? followUpTurnsJson = null,
        string? expectedPriorFollowUpTurnsJson = null,
        string? expectedPriorFollowUpAnswer = null);

    Task<ReviewConfirmationResult> ConfirmCurrentItemAsync(
        Guid sessionId,
        string userId,
        Guid sessionItemId,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        Func<SchedulingState, SchedulingState> review,
        CancellationToken cancellationToken);

    async Task<ReviewConfirmationOutcome> ConfirmCurrentItemDetailedAsync(
        Guid sessionId,
        string userId,
        Guid sessionItemId,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        Func<SchedulingState, SchedulingState> review,
        CancellationToken cancellationToken) =>
        new(await ConfirmCurrentItemAsync(
            sessionId,
            userId,
            sessionItemId,
            rating,
            reviewedAt,
            review,
            cancellationToken));

    Task<SchedulingState?> GetSchedulingStateAsync(
        Guid retrievalItemId,
        string userId,
        CancellationToken cancellationToken) =>
        Task.FromResult<SchedulingState?>(null);

    Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(
        string userId,
        int limit,
        CancellationToken cancellationToken);
}
