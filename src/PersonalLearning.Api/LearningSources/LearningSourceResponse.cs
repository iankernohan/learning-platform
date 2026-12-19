namespace PersonalLearning.Api.LearningSources;

public sealed record LearningSourceResponse(
    Guid Id,
    string OriginalText,
    string? Subject,
    string? Topic,
    string? Source,
    string[]? Tags,
    DateTimeOffset CreatedAt,
    string ProcessingStatus,
    int ProcessingAttemptCount,
    DateTimeOffset? LastProcessingAttemptAt,
    string? ProcessingErrorCode,
    int ConceptCount = 0,
    int NeedsReviewCount = 0,
    int ActiveRetrievalItemCount = 0,
    int ReviewCount = 0,
    DateTimeOffset? NextDueAt = null);
