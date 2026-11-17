using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Application.ReviewSessions;

public sealed class ReviewSelectionPolicy
{
    public const int MaximumDueItemsPerSession = 20;
    public const int MaximumNewItemsPerUtcDay = 5;

    public IReadOnlyList<ReviewSelectionItem> Select(
        ReviewSelectionContext context,
        DateTimeOffset now,
        int maximumDueItemsPerSession = MaximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay = MaximumNewItemsPerUtcDay)
    {
        ArgumentNullException.ThrowIfNull(context);

        var dueItems = context.Candidates
            .Where(candidate =>
                candidate.IsActive &&
                candidate.SchedulingState.State != SchedulingCardState.New &&
                candidate.SchedulingState.Due <= now)
            .GroupBy(candidate => candidate.SchedulingState.Due)
            .OrderBy(group => group.Key)
            .SelectMany(group => MixExerciseTypes(group, candidate => candidate.CreatedAt))
            .Take(maximumDueItemsPerSession)
            .Select(candidate => ToSelectionItem(candidate, isNew: false));

        var remainingNewItemCapacity = Math.Max(
            0,
            maximumNewItemsPerUtcDay - context.NewItemsPresentedToday.Count);
        var newItems = remainingNewItemCapacity == 0
            ? []
            : MixExerciseTypes(
                    context.Candidates.Where(candidate =>
                        candidate.IsActive &&
                        candidate.SchedulingState.State == SchedulingCardState.New &&
                        candidate.SchedulingState.LastReview is null &&
                        !context.NewItemsPresentedToday.Contains(candidate.Id)),
                    candidate => candidate.CreatedAt)
                .Take(remainingNewItemCapacity)
                .Select(candidate => ToSelectionItem(candidate, isNew: true));

        return dueItems.Concat(newItems).ToArray();
    }

    private static IReadOnlyList<ReviewSelectionCandidate> MixExerciseTypes(
        IEnumerable<ReviewSelectionCandidate> candidates,
        Func<ReviewSelectionCandidate, DateTimeOffset> orderBy)
    {
        var queues = candidates
            .GroupBy(candidate => candidate.ExerciseType)
            .OrderBy(group => group.Key)
            .Select(group => new Queue<ReviewSelectionCandidate>(
                group.OrderBy(orderBy).ThenBy(candidate => candidate.Id)))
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

    private static ReviewSelectionItem ToSelectionItem(ReviewSelectionCandidate candidate, bool isNew) =>
        new(candidate.Id, candidate.Prompt, candidate.ExerciseType, isNew);
}
