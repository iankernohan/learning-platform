using PersonalLearning.Application.ReviewSessions;

namespace PersonalLearning.Api.ReviewSessions;

public sealed record ReviewSessionResponse(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    ReviewSessionCurrentItemResponse? CurrentItem,
    ReviewSessionProgressResponse Progress,
    ConfirmedScheduleResponse? LastConfirmedSchedule = null,
    int? RemainingDueCount = null);

public sealed record CurrentItemScheduleResponse(
    string State,
    DateTimeOffset Due,
    DateTimeOffset? LastReview,
    double? Stability,
    double? Difficulty,
    double? Retrievability);

public sealed record RatingPreviewResponse(
    DateTimeOffset NextDueAt,
    double IntervalDays,
    double IntervalHours);

public sealed record ConfirmedScheduleResponse(
    string State,
    DateTimeOffset NextDueAt,
    double? Stability,
    double? Difficulty,
    string? Rating = null,
    DateTimeOffset? ReviewedAt = null);

public sealed record ReviewSessionCurrentItemResponse(
    Guid SessionItemId,
    Guid RetrievalItemId,
    string Prompt,
    string ExerciseType,
    bool IsNew,
    int Position,
    string? Answer,
    string? FollowUpAnswer,
    AnswerEvaluationResponse? Evaluation,
    IReadOnlyList<ReviewFollowUpTurn>? FollowUpTurns = null,
    CurrentItemScheduleResponse? Schedule = null,
    IReadOnlyDictionary<string, RatingPreviewResponse>? RatingPreviews = null);

public sealed record AnswerEvaluationResponse(
    string Correctness,
    string? Completeness,
    string? ConceptualUnderstanding,
    string? Relevance,
    IReadOnlyList<AnswerEvaluationFinding> Omissions,
    IReadOnlyList<AnswerEvaluationFinding> Misconceptions,
    IReadOnlyList<string> EvidenceUsed,
    string Feedback,
    string SuggestedRating,
    double Confidence,
    string? FollowUpQuestion,
    bool FollowUpPurposeful);

public sealed record ReviewSessionProgressResponse(
    int? CurrentItemNumber,
    int CompletedItems,
    int TotalItems);

public sealed record SubmitReviewAnswerRequest(
    Guid SessionItemId,
    string? Answer,
    bool IsFollowUp);

public sealed record ConfirmReviewRatingRequest(
    Guid SessionItemId,
    string? Rating);

public sealed record StartReviewSessionRequest(
    Guid? ConceptId = null,
    bool IncludeEarlyNew = false);

public sealed record DueReviewsResponse(
    int TotalDueCount,
    int OverdueCount,
    int NewCount,
    int EstimatedSessionLimit,
    int RemainingBacklogCount,
    IReadOnlyList<DueTopicResponse> Topics,
    int UpcomingNewCount = 0,
    int CappedNewCount = 0,
    DateTimeOffset? NextDueAt = null);

public sealed record DueTopicResponse(
    Guid ConceptId,
    string ConceptName,
    string? Subject,
    string? Topic,
    int DueCount,
    int OverdueCount,
    int NewCount,
    DateTimeOffset EarliestDueAt,
    double? LowestRetrievability);

public sealed record ReviewHistoryResponse(IReadOnlyList<ReviewHistoryItemResponse> Items);

public sealed record ReviewHistoryItemResponse(
    Guid Id,
    Guid RetrievalItemId,
    DateTimeOffset ReviewedAt,
    string Prompt,
    string ExerciseType,
    string Answer,
    string? FollowUpAnswer,
    AnswerEvaluationResponse Evaluation,
    string ConfirmedRating,
    DateTimeOffset? ResultingDueAt = null,
    string? ResultingState = null);
