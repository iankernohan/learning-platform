using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewSessionServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-04-03T12:00:00Z");

    [Fact]
    public async Task FeedbackIsStoredBeforeRatingConfirmationAndOwnerCanOverrideSuggestion()
    {
        var evaluator = new FakeEvaluator();
        var repository = new FakeReviewSessionRepository();
        var schedulingEngine = new FakeSchedulingEngine();
        var service = Service(repository, evaluator, schedulingEngine);

        var submitted = await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "My answer",
            isFollowUp: false,
            CancellationToken.None);
        var evaluation = JsonSerializer.Deserialize<AnswerEvaluationResult>(
            Assert.IsType<string>(repository.Item.EvaluationJson),
            EvaluationJsonOptions());

        Assert.NotNull(submitted);
        Assert.Equal("My answer", repository.Item.Answer);
        Assert.Equal(SchedulingRating.Good, evaluation!.SuggestedRating);
        Assert.Equal(0, schedulingEngine.ReviewCalls);

        var result = await service.ConfirmRatingAsync(
            repository.Session.Id,
            repository.Item.Id,
            SchedulingRating.Hard,
            Now,
            CancellationToken.None);

        Assert.Equal(ReviewConfirmationResult.Confirmed, result);
        Assert.Equal(SchedulingRating.Hard, repository.ConfirmedRating);
        Assert.Equal(1, schedulingEngine.ReviewCalls);
        Assert.Equal(Now, repository.ReviewedAt);
    }

    [Fact]
    public async Task ConfirmedRatingUsesTheCurrentUsersDesiredRetention()
    {
        var repository = new FakeReviewSessionRepository();
        var schedulingEngine = new FakeSchedulingEngine();
        var preferencesRepository = new FakeReviewPreferencesRepository(
            new ReviewPreferencesRecord("owner", desiredRetention: 0.8));
        var service = Service(repository, new FakeEvaluator(), schedulingEngine, preferencesRepository);
        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "My answer",
            isFollowUp: false,
            CancellationToken.None);

        await service.ConfirmRatingAsync(
            repository.Session.Id,
            repository.Item.Id,
            SchedulingRating.Good,
            Now,
            CancellationToken.None);

        Assert.Equal(0.8, schedulingEngine.LastDesiredRetention);
        Assert.Equal("owner", preferencesRepository.LastReadUserId);
    }

    [Fact]
    public async Task EvaluatorCanRequestOnePurposefulFollowUpBeforeFinalFeedback()
    {
        var evaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 1);
        var repository = new FakeReviewSessionRepository();
        var service = Service(repository, evaluator, new FakeSchedulingEngine());

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Initial answer",
            isFollowUp: false,
            CancellationToken.None);
        var firstEvaluation = JsonSerializer.Deserialize<AnswerEvaluationResult>(
            repository.Item.EvaluationJson!,
            EvaluationJsonOptions());

        Assert.Equal("learns patterns from examples", firstEvaluation!.FollowUpEvidence);
        var question = AnswerEvaluationFollowUpFormatter.Format(firstEvaluation);
        Assert.Equal(
            "How does this approved evidence relate to your answer: “learns patterns from examples”?",
            question);

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Follow-up answer",
            isFollowUp: true,
            CancellationToken.None);
        var finalEvaluation = JsonSerializer.Deserialize<AnswerEvaluationResult>(
            repository.Item.EvaluationJson!,
            EvaluationJsonOptions());

        Assert.Equal("Initial answer", repository.Item.Answer);
        Assert.Equal("Follow-up answer", repository.Item.FollowUpAnswer);
        Assert.Null(finalEvaluation!.FollowUpEvidence);
        Assert.Equal(2, evaluator.CallCount);
        Assert.Equal([true, true], evaluator.AllowFollowUpCalls);
        Assert.Equal(question, evaluator.LastInput!.FollowUpQuestion);
        Assert.Equal("Initial answer", evaluator.LastInput.Answer);
        Assert.Equal("Follow-up answer", evaluator.LastInput.FollowUpAnswer);
    }

    [Fact]
    public async Task EvaluatorSupportsUpToTwoFollowUpTurnsAndEnforcesBound()
    {
        var evaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 2, useV13Contract: true);
        var repository = new FakeReviewSessionRepository();
        var service = Service(repository, evaluator, new FakeSchedulingEngine());

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Initial answer",
            isFollowUp: false,
            CancellationToken.None);

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "First follow-up",
            isFollowUp: true,
            CancellationToken.None);

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Second follow-up",
            isFollowUp: true,
            CancellationToken.None);

        var finalEvaluation = JsonSerializer.Deserialize<AnswerEvaluationResult>(
            repository.Item.EvaluationJson!,
            EvaluationJsonOptions());

        Assert.Equal(3, evaluator.CallCount);
        Assert.Equal([true, true, false], evaluator.AllowFollowUpCalls);
        Assert.Equal("Second follow-up", repository.Item.FollowUpAnswer);
        Assert.Single(evaluator.LastInput!.FollowUpHistory!);
        Assert.Equal("First follow-up", evaluator.LastInput.FollowUpHistory![0].Answer);
        Assert.Null(finalEvaluation!.FollowUpQuestion);
        Assert.False(finalEvaluation.FollowUpPurposeful);

        await Assert.ThrowsAsync<ReviewSessionConflictException>(() =>
            service.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "Third follow-up",
                isFollowUp: true,
                CancellationToken.None));
    }

    [Fact]
    public async Task LearnerCanSkipOptionalFollowUpAndConfirmRatingDirectly()
    {
        var evaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 2, useV13Contract: true);
        var repository = new FakeReviewSessionRepository();
        var schedulingEngine = new FakeSchedulingEngine();
        var service = Service(repository, evaluator, schedulingEngine);

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Initial answer",
            isFollowUp: false,
            CancellationToken.None);

        var result = await service.ConfirmRatingAsync(
            repository.Session.Id,
            repository.Item.Id,
            SchedulingRating.Good,
            Now,
            CancellationToken.None);

        Assert.Equal(ReviewConfirmationResult.Confirmed, result);
        Assert.Equal(1, schedulingEngine.ReviewCalls);
        Assert.Null(repository.Item.FollowUpAnswer);
    }

    [Fact]
    public async Task ConcurrentFollowUpSaveConflictDoesNotOverwriteSavedTurn()
    {
        var repository = new FakeReviewSessionRepository();
        var evaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 2, useV13Contract: true);
        var service = Service(repository, evaluator, new FakeSchedulingEngine());

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Initial answer",
            isFollowUp: false,
            CancellationToken.None);

        var racingEvaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 2, useV13Contract: true)
        {
            OnEvaluateAsync = async () =>
            {
                await service.SubmitAnswerAsync(
                    repository.Session.Id,
                    repository.Item.Id,
                    "Reply A",
                    isFollowUp: true,
                    CancellationToken.None);
            }
        };
        var racingService = Service(repository, racingEvaluator, new FakeSchedulingEngine());

        await Assert.ThrowsAsync<ReviewSessionConflictException>(() =>
            racingService.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "Reply B",
                isFollowUp: true,
                CancellationToken.None));

        Assert.Equal("Reply A", repository.Item.FollowUpAnswer);
        var turns = JsonSerializer.Deserialize<ReviewFollowUpTurn[]>(repository.Item.FollowUpTurnsJson!, EvaluationJsonOptions());
        Assert.Single(turns!);
        Assert.Equal("Reply A", turns![0].Answer);
    }

    [Fact]
    public async Task StaleFollowUpTurnCannotRegressCompletedTwoTurnTranscript()
    {
        var repository = new FakeReviewSessionRepository();
        var evaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 2, useV13Contract: true);
        var service = Service(repository, evaluator, new FakeSchedulingEngine());

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Initial answer",
            isFollowUp: false,
            CancellationToken.None);

        var racingEvaluator = new FakeEvaluator(requestFollowUp: true, maxFollowUps: 2, useV13Contract: true)
        {
            OnEvaluateAsync = async () =>
            {
                await service.SubmitAnswerAsync(
                    repository.Session.Id,
                    repository.Item.Id,
                    "Turn 1 winner",
                    isFollowUp: true,
                    CancellationToken.None);
                await service.SubmitAnswerAsync(
                    repository.Session.Id,
                    repository.Item.Id,
                    "Turn 2 winner",
                    isFollowUp: true,
                    CancellationToken.None);
            }
        };
        var racingService = Service(repository, racingEvaluator, new FakeSchedulingEngine());

        await Assert.ThrowsAsync<ReviewSessionConflictException>(() =>
            racingService.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "Stale turn 1",
                isFollowUp: true,
                CancellationToken.None));

        Assert.Equal("Turn 2 winner", repository.Item.FollowUpAnswer);
        var turns = JsonSerializer.Deserialize<ReviewFollowUpTurn[]>(repository.Item.FollowUpTurnsJson!, EvaluationJsonOptions());
        Assert.Equal(2, turns!.Length);
        Assert.Equal("Turn 1 winner", turns[0].Answer);
        Assert.Equal("Turn 2 winner", turns[1].Answer);
    }

    [Fact]
    public async Task RepeatedAnswerSubmissionDoesNotInvokeEvaluatorAgain()
    {
        var evaluator = new FakeEvaluator();
        var repository = new FakeReviewSessionRepository();
        var service = Service(repository, evaluator, new FakeSchedulingEngine());

        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Same answer",
            isFollowUp: false,
            CancellationToken.None);
        await service.SubmitAnswerAsync(
            repository.Session.Id,
            repository.Item.Id,
            "Same answer",
            isFollowUp: false,
            CancellationToken.None);

        Assert.Equal(1, evaluator.CallCount);
    }

    [Fact]
    public async Task MissingConsentBlocksEvaluationWithoutPersistingAnswerOrChangingSchedule()
    {
        var repository = new FakeReviewSessionRepository();
        var evaluator = new FakeEvaluator();
        var schedulingEngine = new FakeSchedulingEngine();
        var service = Service(
            repository,
            evaluator,
            schedulingEngine,
            consentGate: new FakeConsentGate(isGranted: false));

        await Assert.ThrowsAsync<ProviderConsentRequiredException>(() =>
            service.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "My private answer",
                isFollowUp: false,
                CancellationToken.None));

        Assert.Equal(0, evaluator.CallCount);
        Assert.Null(repository.Item.Answer);
        Assert.Null(repository.Item.EvaluationJson);
        Assert.Null(repository.ConfirmedRating);
        Assert.Equal(0, schedulingEngine.ReviewCalls);
    }

    [Fact]
    public async Task InvalidEvaluationIsNotPersistedAndCannotChangeTheSchedule()
    {
        var evaluator = new FakeEvaluator(returnUngroundedEvidence: true);
        var repository = new FakeReviewSessionRepository();
        var schedulingEngine = new FakeSchedulingEngine();
        var service = Service(repository, evaluator, schedulingEngine);

        await Assert.ThrowsAsync<InvalidAnswerEvaluationException>(() =>
            service.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "Answer with unsupported claims",
                isFollowUp: false,
                CancellationToken.None));

        Assert.Null(repository.Item.Answer);
        Assert.Null(repository.Item.EvaluationJson);
        Assert.Null(repository.ConfirmedRating);
        Assert.Equal(0, schedulingEngine.ReviewCalls);
    }

    [Fact]
    public async Task UngroundedFollowUpIsNotPersistedAndCannotChangeTheSchedule()
    {
        var evaluator = new FakeEvaluator(requestFollowUp: true, returnUngroundedFollowUp: true);
        var repository = new FakeReviewSessionRepository();
        var schedulingEngine = new FakeSchedulingEngine();
        var service = Service(repository, evaluator, schedulingEngine);

        await Assert.ThrowsAsync<InvalidAnswerEvaluationException>(() =>
            service.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "My answer",
                isFollowUp: false,
                CancellationToken.None));

        Assert.Null(repository.Item.Answer);
        Assert.Null(repository.Item.EvaluationJson);
        Assert.Null(repository.ConfirmedRating);
        Assert.Equal(0, schedulingEngine.ReviewCalls);
    }

    [Fact]
    public async Task LegacyUnvalidatedFollowUpCannotBeSubmitted()
    {
        var repository = new FakeReviewSessionRepository();
        repository.Item.SetEvaluation(
            "Initial answer",
            null,
            """{"contractVersion":"1.0","correctness":"Correct","omissions":[],"misconceptions":[],"evidenceUsed":["learns patterns from examples"],"feedback":"learns patterns from examples","suggestedRating":"Good","confidence":0.8,"followUpQuestion":"Why are networks conscious?","followUpPurposeful":true}""");
        var evaluator = new FakeEvaluator();
        var service = Service(repository, evaluator, new FakeSchedulingEngine());

        await Assert.ThrowsAsync<ReviewSessionConflictException>(() =>
            service.SubmitAnswerAsync(
                repository.Session.Id,
                repository.Item.Id,
                "Follow-up answer",
                isFollowUp: true,
                CancellationToken.None));

        Assert.Equal(0, evaluator.CallCount);
        Assert.Null(repository.Item.FollowUpAnswer);
    }

    private static ReviewSessionService Service(
        FakeReviewSessionRepository repository,
        FakeEvaluator evaluator,
        FakeSchedulingEngine schedulingEngine,
        FakeReviewPreferencesRepository? preferencesRepository = null,
        IProviderConsentGate? consentGate = null) =>
        new(
            new FakeCurrentUser("owner"),
            repository,
            new ReviewPreferencesService(
                new FakeCurrentUser("owner"),
                preferencesRepository ?? new FakeReviewPreferencesRepository()),
            new ReviewSelectionPolicy(),
            consentGate ?? new FakeConsentGate(isGranted: true),
            evaluator,
            new PedagogicalAnswerEvaluationValidator(),
            schedulingEngine);

    private static JsonSerializerOptions EvaluationJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject { get; } = subject;
    }

    private sealed class FakeConsentGate(bool isGranted) : IProviderConsentGate
    {
        public Task EnsureGrantedAsync(CancellationToken cancellationToken) =>
            isGranted
                ? Task.CompletedTask
                : Task.FromException(new ProviderConsentRequiredException());
    }

    private sealed class FakeEvaluator(
        bool requestFollowUp = false,
        bool returnUngroundedEvidence = false,
        bool returnUngroundedFollowUp = false,
        int maxFollowUps = 1,
        bool useV13Contract = false) : IAnswerEvaluator
    {
        public int CallCount { get; private set; }
        public AnswerEvaluationInput? LastInput { get; private set; }
        public List<bool> AllowFollowUpCalls { get; } = [];
        public Func<Task>? OnEvaluateAsync { get; init; }

        public Task<AnswerEvaluationResult> EvaluateAsync(
            AnswerEvaluationInput input,
            CancellationToken cancellationToken) =>
            EvaluateAsync(input, allowFollowUp: input.FollowUpAnswer is null, cancellationToken);

        public async Task<AnswerEvaluationResult> EvaluateAsync(
            AnswerEvaluationInput input,
            bool allowFollowUp,
            CancellationToken cancellationToken)
        {
            if (OnEvaluateAsync is not null)
            {
                await OnEvaluateAsync();
            }

            CallCount++;
            LastInput = input;
            AllowFollowUpCalls.Add(allowFollowUp);
            var answerEvidence = input.FollowUpAnswer is null
                ? null
                : new AnswerEvaluationFinding(
                    "learns patterns from examples",
                    "learns patterns from examples",
                    input.FollowUpAnswer);
            var shouldAskFollowUp = requestFollowUp && allowFollowUp && CallCount <= maxFollowUps;
            var contractVersion = useV13Contract
                ? PedagogicalAnswerEvaluationValidator.CurrentContractVersion
                : AnswerEvaluationValidator.CurrentContractVersion;
            return new AnswerEvaluationResult(
                contractVersion,
                AnswerCorrectness.PartiallyCorrect,
                [],
                answerEvidence is null ? [] : [answerEvidence],
                returnUngroundedEvidence ? ["unsupported evidence"] : ["learns patterns from examples"],
                useV13Contract ? "You are on the right track; connect your answer to pattern learning." : "learns patterns from examples",
                SchedulingRating.Good,
                0.8,
                shouldAskFollowUp
                    ? returnUngroundedFollowUp ? "Why are networks conscious?" : "learns patterns from examples"
                    : null,
                shouldAskFollowUp,
                AnswerCompleteness.Partial,
                ConceptualUnderstanding.Partial,
                AnswerRelevance.Relevant,
                shouldAskFollowUp && useV13Contract ? $"Follow-up {CallCount}: How do examples shape patterns?" : null);
        }
    }

    private sealed class FakeSchedulingEngine : ISchedulingEngine
    {
        public int ReviewCalls { get; private set; }
        public double? LastDesiredRetention { get; private set; }

        public SchedulingState Initialize(Guid cardId, DateTimeOffset createdAt) =>
            new(cardId, SchedulingCardState.New, null, null, null, createdAt, null);

        public SchedulingState Review(
            SchedulingState state,
            SchedulingRating rating,
            DateTimeOffset reviewedAt,
            double? desiredRetention = null)
        {
            ReviewCalls++;
            LastDesiredRetention = desiredRetention;
            return state with { LastReview = reviewedAt, Due = reviewedAt.AddDays(1) };
        }

        public double GetRetrievability(SchedulingState state, DateTimeOffset now) => 0.9;
    }

    private sealed class FakeReviewPreferencesRepository(ReviewPreferencesRecord? preferences = null) :
        IReviewPreferencesRepository
    {
        public string? LastReadUserId { get; private set; }

        public Task<ReviewPreferencesRecord?> GetAsync(string userId, CancellationToken cancellationToken)
        {
            LastReadUserId = userId;
            return Task.FromResult(preferences);
        }

        public Task UpsertAsync(ReviewPreferencesRecord value, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<ReviewPreferencesRecord>> GetOptedInPreferencesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReviewPreferencesRecord>>(
                preferences is { EmailRemindersEnabled: true, ReminderEmail: not null } ? [preferences] : []);
    }

    private sealed class FakeReviewSessionRepository : IReviewSessionRepository
    {
        public ReviewSession Session { get; } = new("owner", Now);

        public ReviewSessionItem Item { get; }

        public SchedulingRating? ConfirmedRating { get; private set; }

        public DateTimeOffset? ReviewedAt { get; private set; }

        public FakeReviewSessionRepository()
        {
            Item = new ReviewSessionItem(
                Session.Id,
                "owner",
                Guid.NewGuid(),
                0,
                "Question",
                RetrievalExerciseType.Recall,
                isNew: false);
            Session.AddItem(Item);
        }

        public Task<ReviewSelectionContext> GetSelectionContextAsync(
            string userId,
            DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(new ReviewSelectionContext([], new HashSet<Guid>()));

        public Task<ReviewSession?> StartOrResumeAsync(
            string userId,
            DateTimeOffset now,
            Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems,
            CancellationToken cancellationToken) =>
            Task.FromResult<ReviewSession?>(userId == "owner" ? Session : null);

        public Task<ReviewSession?> GetByIdAndUserAsync(
            Guid sessionId,
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ReviewSession?>(sessionId == Session.Id && userId == "owner" ? Session : null);

        public Task<ReviewAnswerContext?> GetCurrentAnswerContextAsync(
            Guid sessionId,
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ReviewAnswerContext?>(
                sessionId != Session.Id || userId != "owner" || Session.CurrentItemIndex != Item.Order
                    ? null
                    : new ReviewAnswerContext(
                        Session.Id,
                        Item.Id,
                        Item.RetrievalItemId,
                        Item.Order,
                        Item.Prompt,
                        "A reference answer.",
                        "Award credit for examples.",
                        ["learns patterns from examples"],
                        Item.Answer,
                        Item.FollowUpAnswer,
                        Item.EvaluationJson,
                        Item.CompletedAt,
                        Session.CompletedAt,
                        Item.FollowUpTurnsJson));

        public Task<bool> SaveEvaluationAsync(
            Guid sessionId,
            string userId,
            Guid sessionItemId,
            string answer,
            string? followUpAnswer,
            string evaluationJson,
            CancellationToken cancellationToken,
            string? followUpTurnsJson = null,
            string? expectedPriorFollowUpTurnsJson = null,
            string? expectedPriorFollowUpAnswer = null)
        {
            if (sessionId != Session.Id || userId != "owner" || sessionItemId != Item.Id)
            {
                return Task.FromResult(false);
            }

            if (Item.EvaluationJson is not null)
            {
                if (Item.Answer == answer && followUpAnswer is not null)
                {
                    if (Item.FollowUpTurnsJson == expectedPriorFollowUpTurnsJson &&
                        Item.FollowUpAnswer == expectedPriorFollowUpAnswer)
                    {
                        Item.SetEvaluation(answer, followUpAnswer, evaluationJson, followUpTurnsJson);
                        return Task.FromResult(true);
                    }

                    return Task.FromResult(Item.FollowUpAnswer == followUpAnswer &&
                        Item.FollowUpTurnsJson == followUpTurnsJson);
                }

                return Task.FromResult(Item.Answer == answer &&
                    followUpAnswer is null &&
                    Item.FollowUpAnswer is null &&
                    Item.FollowUpTurnsJson is null);
            }

            Item.SetEvaluation(answer, followUpAnswer, evaluationJson, followUpTurnsJson);
            return Task.FromResult(true);
        }

        public Task<ReviewConfirmationResult> ConfirmCurrentItemAsync(
            Guid sessionId,
            string userId,
            Guid sessionItemId,
            SchedulingRating rating,
            DateTimeOffset reviewedAt,
            Func<SchedulingState, SchedulingState> review,
            CancellationToken cancellationToken)
        {
            if (sessionId != Session.Id || userId != "owner")
            {
                return Task.FromResult(ReviewConfirmationResult.NotFound);
            }

            if (Item.CompletedAt is not null)
            {
                return Task.FromResult(ConfirmedRating == rating
                    ? ReviewConfirmationResult.AlreadyConfirmed
                    : ReviewConfirmationResult.Conflict);
            }

            if (sessionItemId != Item.Id)
            {
                return Task.FromResult(ReviewConfirmationResult.Conflict);
            }

            ConfirmedRating = rating;
            ReviewedAt = reviewedAt;
            review(new SchedulingState(
                Item.RetrievalItemId,
                SchedulingCardState.New,
                null,
                null,
                null,
                Now,
                null));
            Session.CompleteCurrentItem(Item, reviewedAt);
            return Task.FromResult(ReviewConfirmationResult.Confirmed);
        }

        public Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(
            string userId,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReviewLog>>([]);
    }
}
