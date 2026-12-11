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

    [Fact]
    public void PrioritizesLowerEstimatedRetrievabilityOverRawDueTimestamp()
    {
        var policy = new ReviewSelectionPolicy(new PersonalLearning.Infrastructure.Scheduling.FsrsSchedulingEngine());
        var highRisk = Candidate(
            Guid.NewGuid(),
            due: Now.AddDays(-1),
            stability: 1.0,
            lastReview: Now.AddDays(-5));
        var lowerRiskOlderDue = Candidate(
            Guid.NewGuid(),
            due: Now.AddDays(-2),
            stability: 10.0,
            lastReview: Now.AddDays(-5));

        var selected = policy.Select(Context([lowerRiskOlderDue, highRisk]), Now);

        Assert.Equal(
            new[] { highRisk.Id, lowerRiskOlderDue.Id },
            selected.Select(item => item.RetrievalItemId));
    }

    [Fact]
    public void InterleavesDueItemsAcrossSubjectsConceptsAndExerciseTypes()
    {
        var conceptA = new ReviewSelectionCandidateConcept(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "Kinematics");
        var conceptB = new ReviewSelectionCandidateConcept(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), "Optics");
        var conceptC = new ReviewSelectionCandidateConcept(Guid.Parse("00000000-0000-0000-0000-0000000000c1"), "Mitosis");

        var p1 = Candidate(new Guid(1, 0, 0, new byte[8]), RetrievalExerciseType.Recall, due: Now.AddDays(-3), subject: "Physics", concepts: [conceptA]);
        var p2 = Candidate(new Guid(2, 0, 0, new byte[8]), RetrievalExerciseType.Recall, due: Now.AddDays(-3), subject: "Physics", concepts: [conceptA]);
        var p3 = Candidate(new Guid(3, 0, 0, new byte[8]), RetrievalExerciseType.Explanation, due: Now.AddDays(-3), subject: "Physics", concepts: [conceptB]);
        var b1 = Candidate(new Guid(4, 0, 0, new byte[8]), RetrievalExerciseType.Application, due: Now.AddDays(-2), subject: "Biology", concepts: [conceptC]);
        var b2 = Candidate(new Guid(5, 0, 0, new byte[8]), RetrievalExerciseType.Recall, due: Now.AddDays(-1), subject: "Biology", concepts: [conceptC]);

        var selected = _policy.Select(Context([p1, p2, p3, b1, b2]), Now);

        Assert.Equal(5, selected.Count);
        Assert.Equal(p1.Id, selected[0].RetrievalItemId);
        Assert.Equal(b2.Id, selected[1].RetrievalItemId);
        Assert.Equal(p3.Id, selected[2].RetrievalItemId);
        Assert.Equal(b1.Id, selected[3].RetrievalItemId);
        Assert.Equal(p2.Id, selected[4].RetrievalItemId);
    }

    [Fact]
    public void HonorsTargetDurationMinutesAsSoftSessionBudgetBoundedByMaxDueItems()
    {
        var dueItems = Enumerable.Range(1, 10)
            .Select(index => Candidate(new Guid(index, 0, 0, new byte[8])))
            .ToArray();
        var newItems = Enumerable.Range(11, 5)
            .Select(index => Candidate(new Guid(index, 0, 0, new byte[8]), state: SchedulingCardState.New))
            .ToArray();

        var shortSession = _policy.Select(
            Context([.. dueItems, .. newItems]),
            Now,
            maximumDueItemsPerSession: 20,
            maximumNewItemsPerUtcDay: 5,
            targetDurationMinutes: 2);
        Assert.Equal(4, shortSession.Count);
        Assert.All(shortSession, item => Assert.False(item.IsNew));

        var mixedShortSession = _policy.Select(
            Context([.. dueItems.Take(2), .. newItems]),
            Now,
            maximumDueItemsPerSession: 20,
            maximumNewItemsPerUtcDay: 5,
            targetDurationMinutes: 2);
        Assert.Equal(4, mixedShortSession.Count);
        Assert.Equal(2, mixedShortSession.Count(item => !item.IsNew));
        Assert.Equal(2, mixedShortSession.Count(item => item.IsNew));

        var maxDueBounded = _policy.Select(
            Context(dueItems),
            Now,
            maximumDueItemsPerSession: 3,
            maximumNewItemsPerUtcDay: 5,
            targetDurationMinutes: 10);
        Assert.Equal(3, maxDueBounded.Count);
    }

    [Fact]
    public void FiltersDueAndNewItemsByConceptId()
    {
        var conceptA = new ReviewSelectionCandidateConcept(Guid.NewGuid(), "Concept A");
        var conceptB = new ReviewSelectionCandidateConcept(Guid.NewGuid(), "Concept B");

        var dueA = Candidate(Guid.NewGuid(), concepts: [conceptA]);
        var newA = Candidate(Guid.NewGuid(), state: SchedulingCardState.New, concepts: [conceptA]);
        var dueB = Candidate(Guid.NewGuid(), concepts: [conceptB]);
        var newB = Candidate(Guid.NewGuid(), state: SchedulingCardState.New, concepts: [conceptB]);

        var selected = _policy.Select(
            Context([dueA, newA, dueB, newB]),
            Now,
            conceptId: conceptA.ConceptId);

        Assert.Equal(
            new[] { dueA.Id, newA.Id },
            selected.Select(item => item.RetrievalItemId));
    }

    [Fact]
    public void ExcludesFutureNewItemsWithinInitialDelayUnlessIncludeEarlyNewIsTrue()
    {
        var dueNew = Candidate(Guid.NewGuid(), state: SchedulingCardState.New, due: Now.AddMinutes(-1));
        var freshNew = Candidate(Guid.NewGuid(), state: SchedulingCardState.New, due: Now.AddHours(24));

        var normalSelected = _policy.Select(Context([freshNew, dueNew]), Now);
        Assert.Equal(dueNew.Id, Assert.Single(normalSelected).RetrievalItemId);

        var earlySelected = _policy.Select(Context([freshNew, dueNew]), Now, includeEarlyNew: true);
        Assert.Equal(
            new[] { dueNew.Id, freshNew.Id },
            earlySelected.Select(item => item.RetrievalItemId));
        Assert.All(earlySelected, item => Assert.True(item.IsNew));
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
        DateTimeOffset? lastReview = null,
        double? stability = null,
        string? subject = null,
        string? topic = null,
        IReadOnlyList<ReviewSelectionCandidateConcept>? concepts = null) =>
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
                stability,
                null,
                due ?? Now.AddDays(-1),
                lastReview),
            subject,
            topic,
            concepts);
}
