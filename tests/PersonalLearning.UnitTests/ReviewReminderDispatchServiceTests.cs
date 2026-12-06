using PersonalLearning.Application.Notifications;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewReminderDispatchServiceTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 12, 6, 14, 0, 0, TimeSpan.Zero);
    private static readonly Uri ReviewUrl = new("https://app.example.test/?view=review");

    [Fact]
    public async Task DispatchesDigestWithOnlyDueCountsTopicTitlesAndReviewUrlAndIsIdempotent()
    {
        var userId = "user-1";
        var conceptId = Guid.NewGuid();
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "learner@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9);
        var candidate = CreateDueCandidate(
            userId,
            conceptId,
            conceptName: "Spaced Repetition",
            subject: "Cognitive Science",
            topic: "Memory",
            dueAt: FixedUtcNow.AddDays(-2),
            state: SchedulingCardState.Review);

        var sender = new FakeReminderSender();
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            sender,
            FixedUtcNow);

        var first = await service.DispatchAsync(CancellationToken.None);
        var second = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(1, first.OptedInUsersChecked);
        Assert.Equal(1, first.SentCount);
        Assert.Equal(0, first.SkippedAlreadyDispatchedCount);

        Assert.Equal(1, second.OptedInUsersChecked);
        Assert.Equal(0, second.SentCount);
        Assert.Equal(1, second.SkippedAlreadyDispatchedCount);

        var sent = Assert.Single(sender.SentMessages);
        Assert.Equal("learner@example.test", sent.RecipientEmail);
        Assert.Equal(1, sent.TotalDueCount);
        Assert.Equal(1, sent.OverdueCount);
        Assert.Equal(ReviewUrl, sent.ReviewUrl);
        var topic = Assert.Single(sent.TopTopics);
        Assert.Equal("Spaced Repetition", topic.ConceptName);
        Assert.Equal("Cognitive Science", topic.Subject);
        Assert.Equal("Memory", topic.Topic);
        Assert.Equal(1, topic.DueCount);

        var formatted = ReviewReminderEmailFormatter.Format(sent);
        Assert.Contains("1 review due (1 overdue)", formatted.Subject);
        Assert.Contains("Spaced Repetition (1 due, 1 overdue) — Cognitive Science / Memory", formatted.PlainTextBody);
        Assert.Contains(ReviewUrl.ToString(), formatted.PlainTextBody);
    }

    [Fact]
    public async Task SuppressesNotificationWhenDueCountIsZero()
    {
        var userId = "user-zero";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "zero@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9);

        var sender = new FakeReminderSender();
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [] },
            dispatchRepo,
            sender,
            FixedUtcNow);

        var result = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(1, result.SkippedZeroDueCount);
        Assert.Equal(0, result.SentCount);
        Assert.Empty(sender.SentMessages);
        Assert.Empty(dispatchRepo.Claims);
    }

    [Fact]
    public async Task SkipsUsersOutsideTheirPreferredLocalReminderWindow()
    {
        var userId = "user-window";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "window@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 18);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Active Recall",
            null,
            null,
            FixedUtcNow.AddHours(-1),
            SchedulingCardState.Review);

        var sender = new FakeReminderSender();
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            sender,
            FixedUtcNow);

        var result = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(1, result.SkippedOutsideWindowCount);
        Assert.Equal(0, result.SentCount);
        Assert.Empty(sender.SentMessages);
    }

    [Fact]
    public async Task ReleasesClaimOnTransientSendFailureSoRetryCanSucceed()
    {
        var userId = "user-retry";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "retry@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Interleaving",
            null,
            null,
            FixedUtcNow.AddHours(-1),
            SchedulingCardState.Review);

        var sender = new FakeReminderSender { ThrowOnNextSend = true };
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            sender,
            FixedUtcNow);

        var first = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, first.FailedCount);
        Assert.Equal(0, first.SentCount);
        Assert.Empty(dispatchRepo.Claims);

        sender.ThrowOnNextSend = false;
        var second = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, second.SentCount);
        Assert.Single(sender.SentMessages);
    }

    [Fact]
    public async Task ThrowsUnavailableWhenSenderIsNotConfigured()
    {
        var service = CreateService(
            [],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>>(),
            new InMemoryDispatchRepository(),
            new UnavailableReviewReminderSender(),
            FixedUtcNow);

        await Assert.ThrowsAsync<ReviewReminderDeliveryUnavailableException>(() =>
            service.DispatchAsync(CancellationToken.None));
    }

    private static ReviewReminderDispatchService CreateService(
        IReadOnlyList<ReviewPreferencesRecord> optedInPreferences,
        IReadOnlyDictionary<string, IReadOnlyList<ReviewSelectionCandidate>> candidatesByUser,
        IReviewReminderDispatchRepository dispatchRepository,
        IReviewReminderSender sender,
        DateTimeOffset utcNow) =>
        new(
            new FakePreferencesRepository(optedInPreferences),
            dispatchRepository,
            new FakeSessionRepository(candidatesByUser),
            new FakeSchedulingEngine(),
            sender,
            new ReviewReminderDispatchOptions(ReviewUrl),
            new FixedTimeProvider(utcNow));

    private static ReviewSelectionCandidate CreateDueCandidate(
        string userId,
        Guid conceptId,
        string conceptName,
        string? subject,
        string? topic,
        DateTimeOffset dueAt,
        SchedulingCardState state)
    {
        var itemId = Guid.NewGuid();
        var schedulingState = new SchedulingState(
            itemId,
            state,
            Step: null,
            Stability: 2.0,
            Difficulty: 5.0,
            Due: dueAt,
            LastReview: dueAt.AddDays(-1));

        return new ReviewSelectionCandidate(
            itemId,
            "Question prompt?",
            RetrievalExerciseType.Recall,
            IsActive: true,
            CreatedAt: dueAt.AddDays(-2),
            SchedulingState: schedulingState,
            Subject: subject,
            Topic: topic,
            Concepts: [new ReviewSelectionCandidateConcept(conceptId, conceptName)]);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakePreferencesRepository(IReadOnlyList<ReviewPreferencesRecord> optedIn)
        : IReviewPreferencesRepository
    {
        public Task<ReviewPreferencesRecord?> GetAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(optedIn.FirstOrDefault(p => p.UserId == userId));

        public Task UpsertAsync(ReviewPreferencesRecord preferences, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<ReviewPreferencesRecord>> GetOptedInPreferencesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(optedIn);
    }

    private sealed class InMemoryDispatchRepository : IReviewReminderDispatchRepository
    {
        public HashSet<(string UserId, DateOnly DispatchDate)> Claims { get; } = [];

        public Task<bool> TryClaimDispatchAsync(ReviewReminderDispatch dispatch, CancellationToken cancellationToken) =>
            Task.FromResult(Claims.Add((dispatch.UserId, dispatch.DispatchDate)));

        public Task ReleaseClaimAsync(string userId, DateOnly dispatchDate, CancellationToken cancellationToken)
        {
            Claims.Remove((userId, dispatchDate));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSessionRepository(
        IReadOnlyDictionary<string, IReadOnlyList<ReviewSelectionCandidate>> candidatesByUser)
        : IReviewSessionRepository
    {
        public Task<ReviewSelectionContext> GetSelectionContextAsync(
            string userId,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken)
        {
            candidatesByUser.TryGetValue(userId, out var candidates);
            return Task.FromResult(new ReviewSelectionContext(candidates ?? [], new HashSet<Guid>()));
        }

        public Task<ReviewSession?> StartOrResumeAsync(
            string userId,
            DateTimeOffset now,
            Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<ReviewSession?> GetByIdAndUserAsync(Guid sessionId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<ReviewAnswerContext?> GetCurrentAnswerContextAsync(Guid sessionId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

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
            string? expectedPriorFollowUpAnswer = null) =>
            throw new NotImplementedException();

        public Task<ReviewConfirmationResult> ConfirmCurrentItemAsync(
            Guid sessionId,
            string userId,
            Guid sessionItemId,
            SchedulingRating rating,
            DateTimeOffset reviewedAt,
            Func<SchedulingState, SchedulingState> review,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(string userId, int limit, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }

    private sealed class FakeSchedulingEngine : ISchedulingEngine
    {
        public SchedulingState Initialize(Guid cardId, DateTimeOffset createdAt) =>
            throw new NotImplementedException();

        public SchedulingState Review(
            SchedulingState state,
            SchedulingRating rating,
            DateTimeOffset reviewedAt,
            double? desiredRetention = null) =>
            throw new NotImplementedException();

        public double GetRetrievability(SchedulingState state, DateTimeOffset asOf) => 0.85;
    }

    private sealed class FakeReminderSender : IReviewReminderSender
    {
        public bool ThrowOnNextSend { get; set; }

        public List<ReviewReminderMessage> SentMessages { get; } = [];

        public Task SendAsync(ReviewReminderMessage message, CancellationToken cancellationToken)
        {
            if (ThrowOnNextSend)
            {
                throw new InvalidOperationException("Simulated transient SMTP error.");
            }

            SentMessages.Add(message);
            return Task.CompletedTask;
        }
    }
}
