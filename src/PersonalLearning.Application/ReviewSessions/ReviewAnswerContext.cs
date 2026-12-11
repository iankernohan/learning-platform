using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Application.ReviewSessions;

public sealed record ReviewAnswerContext(
    Guid SessionId,
    Guid SessionItemId,
    Guid RetrievalItemId,
    int Position,
    string Prompt,
    string ReferenceAnswer,
    string EvaluationRubric,
    IReadOnlyList<string> SourceEvidence,
    string? Answer,
    string? FollowUpAnswer,
    string? EvaluationJson,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? SessionCompletedAt,
    string? FollowUpTurnsJson = null);

public enum ReviewConfirmationResult
{
    Confirmed,
    AlreadyConfirmed,
    NotFound,
    Conflict
}

public sealed record ReviewConfirmationOutcome(
    ReviewConfirmationResult Result,
    SchedulingState? ResultingState = null);
