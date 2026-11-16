using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.ReviewSessions;

public sealed record ReviewSelectionCandidate(
    Guid Id,
    string Prompt,
    RetrievalExerciseType ExerciseType,
    bool IsActive,
    DateTimeOffset CreatedAt,
    SchedulingState SchedulingState);

public sealed record ReviewSelectionItem(
    Guid RetrievalItemId,
    string Prompt,
    RetrievalExerciseType ExerciseType,
    bool IsNew);

public sealed record ReviewSelectionContext(
    IReadOnlyCollection<ReviewSelectionCandidate> Candidates,
    IReadOnlySet<Guid> NewItemsPresentedToday);
