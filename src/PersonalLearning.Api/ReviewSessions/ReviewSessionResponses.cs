namespace PersonalLearning.Api.ReviewSessions;

public sealed record ReviewSessionResponse(
    Guid Id,
    DateTimeOffset StartedAt,
    ReviewSessionCurrentItemResponse? CurrentItem,
    ReviewSessionProgressResponse Progress);

public sealed record ReviewSessionCurrentItemResponse(
    Guid RetrievalItemId,
    string Prompt,
    string ExerciseType,
    bool IsNew,
    int Position);

public sealed record ReviewSessionProgressResponse(
    int? CurrentItemNumber,
    int CompletedItems,
    int TotalItems);
