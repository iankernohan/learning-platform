namespace PersonalLearning.Api.LearningSources;

public sealed record CaptureAndProcessResponse(
    LearningSourceResponse Source,
    bool Saved,
    bool Extracted,
    int ItemsGenerated,
    int NeedsReviewCount,
    bool AiUnavailable,
    bool ConsentRequired,
    string? ProcessingError);
