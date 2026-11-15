namespace PersonalLearning.Application.Scheduling;

public enum SchedulingCardState
{
    New,
    Learning,
    Review,
    Relearning
}

public sealed record SchedulingState(
    Guid CardId,
    SchedulingCardState State,
    int? Step,
    double? Stability,
    double? Difficulty,
    DateTimeOffset Due,
    DateTimeOffset? LastReview);

public enum SchedulingRating
{
    Again,
    Hard,
    Good,
    Easy
}
