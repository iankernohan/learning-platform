namespace PersonalLearning.Application.ReviewSessions;

public sealed record DueReviewsSummary(
    int TotalDueCount,
    int OverdueCount,
    int NewCount,
    int EstimatedSessionLimit,
    int RemainingBacklogCount,
    IReadOnlyList<DueTopicSummary> Topics,
    int UpcomingNewCount = 0,
    int CappedNewCount = 0,
    DateTimeOffset? NextDueAt = null);

public sealed record DueTopicSummary(
    Guid ConceptId,
    string ConceptName,
    string? Subject,
    string? Topic,
    int DueCount,
    int OverdueCount,
    int NewCount,
    DateTimeOffset EarliestDueAt,
    double? LowestRetrievability);
