namespace PersonalLearning.Api.LearningSources;

public sealed record LearningSourceCollectionResponse(
    IReadOnlyList<LearningSourceResponse> Items,
    int Offset,
    int Limit,
    long TotalCount);
