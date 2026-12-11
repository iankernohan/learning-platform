using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewSessions;

public sealed class ReviewSelectionPolicy(ISchedulingEngine? schedulingEngine = null)
{
    public const int MaximumDueItemsPerSession = ReviewPreferencesRecord.DefaultMaximumDueItemsPerSession;
    public const int MaximumNewItemsPerUtcDay = ReviewPreferencesRecord.DefaultMaximumNewItemsPerUtcDay;
    public const int EstimatedItemsPerMinute = 2;

    public static int ComputeSessionItemBudget(int targetDurationMinutes) =>
        Math.Max(1, targetDurationMinutes) * EstimatedItemsPerMinute;

    public IReadOnlyList<ReviewSelectionItem> Select(
        ReviewSelectionContext context,
        DateTimeOffset now,
        int maximumDueItemsPerSession = MaximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay = MaximumNewItemsPerUtcDay,
        int targetDurationMinutes = ReviewPreferencesRecord.DefaultTargetDurationMinutes,
        Guid? conceptId = null,
        bool includeEarlyNew = false)
    {
        ArgumentNullException.ThrowIfNull(context);

        var sessionBudget = ComputeSessionItemBudget(targetDurationMinutes);
        var effectiveMaxDueItems = Math.Min(Math.Max(0, maximumDueItemsPerSession), sessionBudget);

        var prioritizedDue = context.Candidates
            .Where(candidate =>
                candidate.IsActive &&
                candidate.SchedulingState.State != SchedulingCardState.New &&
                candidate.SchedulingState.Due <= now &&
                MatchesConcept(candidate, conceptId))
            .Select((candidate, _) => (
                Candidate: candidate,
                Retrievability: GetRetrievability(candidate.SchedulingState, now)))
            .OrderBy(entry => entry.Retrievability)
            .ThenBy(entry => entry.Candidate.SchedulingState.Due)
            .ThenBy(entry => entry.Candidate.CreatedAt)
            .ThenBy(entry => entry.Candidate.Id)
            .Take(effectiveMaxDueItems)
            .Select(entry => entry.Candidate)
            .ToArray();

        var dueItems = InterleaveAcrossTopicsAndTypes(prioritizedDue)
            .Select(candidate => ToSelectionItem(candidate, isNew: false))
            .ToArray();

        var remainingSessionBudget = Math.Max(0, sessionBudget - dueItems.Length);
        var newItems = SelectNewCandidates(
                context,
                now,
                maximumNewItemsPerUtcDay,
                remainingSessionBudget,
                conceptId,
                includeEarlyNew)
            .Select(candidate => ToSelectionItem(candidate, isNew: true))
            .ToArray();

        return dueItems.Concat(newItems).ToArray();
    }

    internal static IReadOnlyList<ReviewSelectionCandidate> SelectNewCandidates(
        ReviewSelectionContext context,
        DateTimeOffset now,
        int maximumNewItemsPerUtcDay,
        int? maxItemsToTake = null,
        Guid? conceptId = null,
        bool includeEarlyNew = false)
    {
        ArgumentNullException.ThrowIfNull(context);

        var remainingNewItemCapacity = Math.Max(
            0,
            maximumNewItemsPerUtcDay - context.NewItemsPresentedToday.Count);
        var effectiveMaxNewItems = maxItemsToTake is null
            ? remainingNewItemCapacity
            : Math.Min(remainingNewItemCapacity, Math.Max(0, maxItemsToTake.Value));

        if (effectiveMaxNewItems == 0)
        {
            return [];
        }

        var eligibleNew = context.Candidates
            .Where(candidate =>
                candidate.IsActive &&
                candidate.SchedulingState.State == SchedulingCardState.New &&
                candidate.SchedulingState.LastReview is null &&
                (includeEarlyNew || candidate.SchedulingState.Due <= now) &&
                !context.NewItemsPresentedToday.Contains(candidate.Id) &&
                MatchesConcept(candidate, conceptId))
            .OrderBy(candidate => candidate.SchedulingState.Due > now)
            .ThenBy(candidate => candidate.CreatedAt)
            .ThenBy(candidate => candidate.Id)
            .ToArray();

        return InterleaveAcrossTopicsAndTypes(eligibleNew)
            .Take(effectiveMaxNewItems)
            .ToArray();
    }

    private double GetRetrievability(SchedulingState state, DateTimeOffset now)
    {
        if (schedulingEngine is null || state.Stability is null || state.LastReview is null)
        {
            return 0.0;
        }

        return schedulingEngine.GetRetrievability(state, now);
    }

    private static bool MatchesConcept(ReviewSelectionCandidate candidate, Guid? conceptId) =>
        conceptId is null ||
        (candidate.Concepts is not null && candidate.Concepts.Any(c => c.ConceptId == conceptId.Value));

    private static IReadOnlyList<ReviewSelectionCandidate> InterleaveAcrossTopicsAndTypes(
        IReadOnlyList<ReviewSelectionCandidate> orderedCandidates)
    {
        if (orderedCandidates.Count <= 1)
        {
            return orderedCandidates;
        }

        var subjectBuckets = orderedCandidates
            .Select((candidate, rank) => (
                Candidate: candidate,
                Rank: rank,
                SubjectKey: GetSubjectKey(candidate),
                ConceptKey: GetConceptKey(candidate)))
            .GroupBy(entry => entry.SubjectKey, StringComparer.Ordinal)
            .OrderBy(group => group.Min(entry => entry.Rank))
            .Select(subjectGroup => new Queue<Queue<ReviewSelectionCandidate>>(
                subjectGroup
                    .GroupBy(entry => entry.ConceptKey, StringComparer.Ordinal)
                    .OrderBy(conceptGroup => conceptGroup.Min(entry => entry.Rank))
                    .Select(conceptGroup => new Queue<ReviewSelectionCandidate>(
                        InterleaveExerciseTypes(conceptGroup.Select(entry => (entry.Candidate, entry.Rank)))))))
            .ToArray();

        var result = new List<ReviewSelectionCandidate>(orderedCandidates.Count);
        while (result.Count < orderedCandidates.Count)
        {
            foreach (var subjectQueue in subjectBuckets)
            {
                if (!subjectQueue.TryDequeue(out var conceptQueue))
                {
                    continue;
                }

                if (conceptQueue.TryDequeue(out var candidate))
                {
                    result.Add(candidate);
                }

                if (conceptQueue.Count > 0)
                {
                    subjectQueue.Enqueue(conceptQueue);
                }
            }
        }

        return result;
    }

    private static IReadOnlyList<ReviewSelectionCandidate> InterleaveExerciseTypes(
        IEnumerable<(ReviewSelectionCandidate Candidate, int Rank)> candidates)
    {
        var queues = candidates
            .GroupBy(entry => entry.Candidate.ExerciseType)
            .OrderBy(group => group.Key)
            .Select(group => new Queue<ReviewSelectionCandidate>(
                group.OrderBy(entry => entry.Rank).Select(entry => entry.Candidate)))
            .ToArray();

        var mixed = new List<ReviewSelectionCandidate>();
        while (queues.Any(queue => queue.Count > 0))
        {
            foreach (var queue in queues)
            {
                if (queue.TryDequeue(out var candidate))
                {
                    mixed.Add(candidate);
                }
            }
        }

        return mixed;
    }

    private static string GetConceptKey(ReviewSelectionCandidate candidate) =>
        candidate.Concepts is { Count: > 0 }
            ? candidate.Concepts.OrderBy(c => c.ConceptId).First().ConceptId.ToString("N")
            : "default";

    private static string GetSubjectKey(ReviewSelectionCandidate candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate.Subject))
        {
            return $"s:{candidate.Subject.Trim().ToLowerInvariant()}";
        }

        if (!string.IsNullOrWhiteSpace(candidate.Topic))
        {
            return $"t:{candidate.Topic.Trim().ToLowerInvariant()}";
        }

        return candidate.Concepts is { Count: > 0 }
            ? $"c:{GetConceptKey(candidate)}"
            : "default";
    }

    private static ReviewSelectionItem ToSelectionItem(ReviewSelectionCandidate candidate, bool isNew) =>
        new(candidate.Id, candidate.Prompt, candidate.ExerciseType, isNew);
}
