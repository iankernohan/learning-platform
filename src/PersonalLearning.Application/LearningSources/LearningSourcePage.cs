using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public sealed record LearningSourcePage(
    IReadOnlyList<LearningSource> Items,
    int Offset,
    int Limit,
    long TotalCount);
