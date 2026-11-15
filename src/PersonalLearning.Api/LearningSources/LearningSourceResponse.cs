namespace PersonalLearning.Api.LearningSources;

public sealed record LearningSourceResponse(
    Guid Id,
    string OriginalText,
    string? Subject,
    string? Topic,
    string? Source,
    string[]? Tags,
    DateTimeOffset CreatedAt);
