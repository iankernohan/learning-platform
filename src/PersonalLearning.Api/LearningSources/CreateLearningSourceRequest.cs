namespace PersonalLearning.Api.LearningSources;

public sealed record CreateLearningSourceRequest(
    string? OriginalText,
    string? Subject,
    string? Topic,
    string? Source,
    string[]? Tags);
