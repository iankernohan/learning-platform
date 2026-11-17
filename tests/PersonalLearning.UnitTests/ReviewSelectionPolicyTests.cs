using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;

public sealed class ReviewSelectionPolicyTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-04-03T12:00:00Z");
    private readonly ReviewSelectionPolicy _policy = new();

    [Fact]
    public void SelectsOldestDueItemsFirstWithStableTieBreaking()
    {
        var firstId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var secondId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var candidates = new[]
        {
            Candidate(secondId, due: Now.AddDays(-1)),
            Candidate(Guid.NewGuid(), due: Now.AddDays(-2)),
            Candidate(firstId, due: Now.AddDays(-1))
        };

        var selected = _policy.Select(Context(candidates), Now);

        Assert.Equal(
            new[] { candidates[1].Id, firstId, secondId },
            selected.Select(item => item.RetrievalItemId));
        Assert.All(selected, item => Assert.False(item.IsNew));
    }

    [Fact]
    public void IncludesItemsDueExactlyAtNowAndExcludesFutureItems()
    {
        var due = Candidate(Guid.NewGuid(), due: Now);
        var future = Candidate(Guid.NewGuid(), due: Now.AddTicks(1));

        var selected = _policy.Select(Context([future, due]), Now);

        Assert.Equal(due.Id, Assert.Single(selected).RetrievalItemId);
    }

    [Fact]
    public void ExcludesInactiveDueAndNewItems()
    {
        var inactiveDue = Candidate(Guid.NewGuid(), isActive: false);
        var inactiveNew = Candidate(Guid.NewGuid(), state: SchedulingCardState.New, isActive: false);

        var selected = _policy.Select(Context([inactiveDue, inactiveNew]), Now);

        Assert.Empty(selected);
    }

    [Fact]
    public void MixesAvailableExerciseTypesAndKeepsDueItemsBeforeNewItems()
    {
        var due = Candidate(Guid.NewGuid(), RetrievalExerciseType.Recall);
        var newItems = Enum.GetValues<RetrievalExerciseType>()
            .Select(type => Candidate(Guid.NewGuid(), type, SchedulingCardState.New))
            .ToArray();

        var selected = _policy.Select(Context([.. newItems, due]), Now);

        Assert.Equal(due.Id, selected[0].RetrievalItemId);
        Assert.Equal(
            Enum.GetValues<RetrievalExerciseType>(),
            selected.Skip(1).Select(item => item.ExerciseType));
        Assert.All(selected.Skip(1), item => Assert.True(item.IsNew));
    }

    [Fact]
    public void SelectsNoMoreThanTwentyDueItems()
    {
        var candidates = Enumerable.Range(1, 25)
            .Select(index => Candidate(new Guid(index, 0, 0, new byte[8])))
            .ToArray();

        var selected = _policy.Select(Context(candidates), Now);

        Assert.Equal(20, selected.Count);
        Assert.Equal(
            candidates.OrderBy(candidate => candidate.Id).Take(20).Select(candidate => candidate.Id),
            selected.Select(item => item.RetrievalItemId));
    }

    [Fact]
    public void AppliesConfiguredDueAndNewItemLimits()
    {
        var dueItems = Enumerable.Range(1, 5)
            .Select(index => Candidate(new Guid(index, 0, 0, new byte[8])))
            .ToArray();
        var newItems = Enumerable.Range(6, 5)
            .Select(index => Candidate(
                new Guid(index, 0, 0, new byte[8]),
                state: SchedulingCardState.New))
            .ToArray();

        var selected = _policy.Select(
            Context([.. dueItems, .. newItems]),
            Now,
            maximumDueItemsPerSession: 2,
            maximumNewItemsPerUtcDay: 1);

        Assert.Equal(3, selected.Count);
        Assert.Equal(2, selected.Count(item => !item.IsNew));
        Assert.Equal(1, selected.Count(item => item.IsNew));
    }

    [Fact]
    public void AllowsDisablingNewItemsWithoutChangingDueSelection()
    {
        var due = Candidate(Guid.NewGuid());
        var newItem = Candidate(Guid.NewGuid(), state: SchedulingCardState.New);

        var selected = _policy.Select(Context([due, newItem]), Now, maximumNewItemsPerUtcDay: 0);

        Assert.Equal(due.Id, Assert.Single(selected).RetrievalItemId);
    }

    [Fact]
    public void CountsNewExposureAcrossSessionsAndDoesNotSelectPreviouslyPresentedItemsAgain()
    {
        var candidates = Enumerable.Range(1, 8)
            .Select(index => Candidate(
                new Guid(index, 0, 0, new byte[8]),
                state: SchedulingCardState.New))
            .ToArray();
        var alreadyPresented = candidates.Take(3).Select(candidate => candidate.Id).ToHashSet();

        var selected = _policy.Select(Context(candidates, alreadyPresented), Now);

        Assert.Equal(2, selected.Count);
        Assert.DoesNotContain(selected, item => alreadyPresented.Contains(item.RetrievalItemId));
        Assert.Equal(candidates.Skip(3).Take(2).Select(candidate => candidate.Id), selected.Select(item => item.RetrievalItemId));
        Assert.All(selected, item => Assert.True(item.IsNew));
    }

    [Fact]
    public void OnlyNeverReviewedNewItemsConsumeNewItemCapacity()
    {
        var reviewedNew = Candidate(
            Guid.NewGuid(),
            state: SchedulingCardState.New,
            lastReview: Now.AddDays(-1));
        var eligibleNew = Candidate(Guid.NewGuid(), state: SchedulingCardState.New);

        var selected = _policy.Select(Context([reviewedNew, eligibleNew]), Now);

        Assert.Equal(eligibleNew.Id, Assert.Single(selected).RetrievalItemId);
    }

    private static ReviewSelectionContext Context(
        IReadOnlyCollection<ReviewSelectionCandidate> candidates,
        IReadOnlySet<Guid>? presented = null) =>
        new(candidates, presented ?? new HashSet<Guid>());

    private static ReviewSelectionCandidate Candidate(
        Guid id,
        RetrievalExerciseType exerciseType = RetrievalExerciseType.Recall,
        SchedulingCardState state = SchedulingCardState.Review,
        bool isActive = true,
        DateTimeOffset? due = null,
        DateTimeOffset? lastReview = null) =>
        new(
            id,
            $"Prompt {id}",
            exerciseType,
            isActive,
            Now.AddDays(-1),
            new SchedulingState(
                id,
                state,
                null,
                null,
                null,
                due ?? Now.AddDays(-1),
                lastReview));
}
