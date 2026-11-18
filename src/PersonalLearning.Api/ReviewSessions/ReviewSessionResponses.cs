using System.Text.Json;
using PersonalLearning.Application.ReviewSessions;

namespace PersonalLearning.Api.ReviewSessions;

public sealed record ReviewSessionResponse(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    ReviewSessionCurrentItemResponse? CurrentItem,
    ReviewSessionProgressResponse Progress,
    IReadOnlyList<JsonElement> A2ui);

public sealed record ReviewSessionCurrentItemResponse(
    Guid SessionItemId,
    Guid RetrievalItemId,
    string Prompt,
    string ExerciseType,
    bool IsNew,
    int Position,
    string? Answer,
    string? FollowUpAnswer,
    AnswerEvaluationResponse? Evaluation);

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
    string ConfirmedRating);
