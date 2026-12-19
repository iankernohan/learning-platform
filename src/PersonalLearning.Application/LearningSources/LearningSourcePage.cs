using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public sealed record LearningSourcePage(
    IReadOnlyList<LearningSource> Items,
    int Offset,
    int Limit,
    long TotalCount);

public enum LearningSourceStatusFilter
{
    All = 0,
    NeedsReview = 1,
    Unprocessed = 2,
    Ready = 3,
}

public sealed record LearningSourceListFilter(
    string? Query = null,
    LearningSourceStatusFilter Status = LearningSourceStatusFilter.All);

public sealed record LearningSourceSummary(
    LearningSource Source,
    int ConceptCount = 0,
    int NeedsReviewCount = 0,
    int ActiveRetrievalItemCount = 0,
    int ReviewCount = 0,
    DateTimeOffset? NextDueAt = null);

public sealed record LearningSourceSummaryPage(
    IReadOnlyList<LearningSourceSummary> Items,
    int Offset,
    int Limit,
    long TotalCount);
