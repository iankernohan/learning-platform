using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.ReviewSessions;

public sealed record ReviewSelectionCandidateConcept(
    Guid ConceptId,
    string Name);

public sealed record ReviewSelectionCandidate(
    Guid Id,
    string Prompt,
    RetrievalExerciseType ExerciseType,
    bool IsActive,
    DateTimeOffset CreatedAt,
    SchedulingState SchedulingState,
    string? Subject = null,
    string? Topic = null,
    IReadOnlyList<ReviewSelectionCandidateConcept>? Concepts = null);

public sealed record ReviewSelectionItem(
    Guid RetrievalItemId,
    string Prompt,
    RetrievalExerciseType ExerciseType,
    bool IsNew);

public sealed record ReviewSelectionContext(
    IReadOnlyCollection<ReviewSelectionCandidate> Candidates,
    IReadOnlySet<Guid> NewItemsPresentedToday);
