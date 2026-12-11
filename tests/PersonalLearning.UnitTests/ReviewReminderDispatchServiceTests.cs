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
    public async Task ThrowsUnavailableWhenBothSendersAreNotConfigured()
    {
        var service = CreateService(
            [],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>>(),
            new InMemoryDispatchRepository(),
            new UnavailableReviewReminderSender(),
            FixedUtcNow,
            new UnavailableWebPushReminderSender());

        await Assert.ThrowsAsync<ReviewReminderDeliveryUnavailableException>(() =>
            service.DispatchAsync(CancellationToken.None));
    }

    [Fact]
    public async Task DispatchesPushWhenEmailSenderIsUnavailableAndUpdatesLastUsedAt()
    {
        var userId = "user-push";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Secret Concept Name",
            "Secret Subject",
            "Secret Topic",
            FixedUtcNow.AddDays(-1),
            SchedulingCardState.Review);

        var subscription = CreatePushSubscription(userId, "https://web.push.apple.com/sub-1");
        var pushRepo = new InMemoryPushSubscriptionRepository([subscription]);
        var pushSender = new FakeWebPushSender();
        var dispatchRepo = new InMemoryDispatchRepository();

        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            new UnavailableReviewReminderSender(),
            FixedUtcNow,
            pushSender,
            pushRepo);

        var first = await service.DispatchAsync(CancellationToken.None);
        var second = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(1, first.OptedInUsersChecked);
        Assert.Equal(0, first.SentCount);
        Assert.Equal(1, first.PushSentCount);
        Assert.Equal(0, first.PushPrunedCount);
        Assert.Equal(0, first.PushFailedCount);

        Assert.Equal(0, second.PushSentCount);
        Assert.Equal(1, second.SkippedAlreadyDispatchedCount);

        var sent = Assert.Single(pushSender.SentPayloads);
        Assert.Equal(1, sent.Payload.DueCount);
        Assert.Equal(1, sent.Payload.OverdueCount);
        Assert.DoesNotContain("Secret Concept Name", sent.Payload.ToJson());
        Assert.DoesNotContain("Question prompt?", sent.Payload.ToJson());
        Assert.Equal(FixedUtcNow, pushRepo.Subscriptions[0].LastUsedAt);
    }

    [Fact]
    public async Task DispatchesEmailAndPushIndependentlyWithoutCrossChannelBlocking()
    {
        var userId = "user-both";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "both@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Dual Coding",
            null,
            null,
            FixedUtcNow.AddHours(-2),
            SchedulingCardState.Review);

        var subscription = CreatePushSubscription(userId, "https://fcm.googleapis.com/fcm/send/abc");
        var pushRepo = new InMemoryPushSubscriptionRepository([subscription]);
        var emailSender = new FakeReminderSender();
        var pushSender = new FakeWebPushSender();
        var dispatchRepo = new InMemoryDispatchRepository();
        // Pre-claim email only for today.
        dispatchRepo.Claims.Add((userId, DateOnly.FromDateTime(FixedUtcNow.UtcDateTime), ReviewReminderDispatch.EmailChannel));

        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            emailSender,
            FixedUtcNow,
            pushSender,
            pushRepo);

        var result = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(0, result.SentCount);
        Assert.Equal(1, result.PushSentCount);
        Assert.Equal(0, result.SkippedAlreadyDispatchedCount);
        Assert.Empty(emailSender.SentMessages);
        Assert.Single(pushSender.SentPayloads);
    }

    [Fact]
    public async Task PrunesGoneSubscriptionsAndKeepsClaimWhenAnotherDeviceSucceeds()
    {
        var userId = "user-multi-device";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Retrieval Practice",
            null,
            null,
            FixedUtcNow.AddHours(-2),
            SchedulingCardState.Review);

        var subOk = CreatePushSubscription(userId, "https://web.push.apple.com/ok");
        var subGone = CreatePushSubscription(userId, "https://web.push.apple.com/gone");
        var subFail = CreatePushSubscription(userId, "https://web.push.apple.com/fail");
        var pushRepo = new InMemoryPushSubscriptionRepository([subOk, subGone, subFail]);
        var pushSender = new FakeWebPushSender();
        pushSender.ResultsByEndpoint[subGone.Endpoint] = new WebPushDeliveryResult(WebPushDeliveryStatus.SubscriptionGone, 410);
        pushSender.ResultsByEndpoint[subFail.Endpoint] = new WebPushDeliveryResult(WebPushDeliveryStatus.Failed, 502);
        var dispatchRepo = new InMemoryDispatchRepository();

        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            new UnavailableReviewReminderSender(),
            FixedUtcNow,
            pushSender,
            pushRepo);

        var result = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(1, result.PushSentCount);
        Assert.Equal(1, result.PushPrunedCount);
        Assert.Equal(1, result.PushFailedCount);
        Assert.DoesNotContain(pushRepo.Subscriptions, s => s.Id == subGone.Id);
        Assert.Contains(pushRepo.Subscriptions, s => s.Id == subOk.Id);
        Assert.Contains(pushRepo.Subscriptions, s => s.Id == subFail.Id);
        Assert.Single(dispatchRepo.Claims);
    }

    [Fact]
    public async Task ReleasesPushClaimWhenAllDevicesFailSoRetryCanSucceed()
    {
        var userId = "user-push-retry";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Elaboration",
            null,
            null,
            FixedUtcNow.AddHours(-1),
            SchedulingCardState.Review);

        var sub = CreatePushSubscription(userId, "https://web.push.apple.com/retry");
        var pushRepo = new InMemoryPushSubscriptionRepository([sub]);
        var pushSender = new FakeWebPushSender();
        pushSender.ResultsByEndpoint[sub.Endpoint] = new WebPushDeliveryResult(WebPushDeliveryStatus.Failed, 503);
        var dispatchRepo = new InMemoryDispatchRepository();

        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            new UnavailableReviewReminderSender(),
            FixedUtcNow,
            pushSender,
            pushRepo);

        var first = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(0, first.PushSentCount);
        Assert.Equal(1, first.PushFailedCount);
        Assert.Empty(dispatchRepo.Claims);

        pushSender.ResultsByEndpoint.Clear();
        var second = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, second.PushSentCount);
        Assert.Equal(0, second.PushFailedCount);
        Assert.Single(dispatchRepo.Claims);
    }

    [Fact]
    public async Task SuppressesPushWhenZeroDueOrOutsideWindow()
    {
        var zeroUser = "user-push-zero";
        var windowUser = "user-push-window";
        var zeroPrefs = new ReviewPreferencesRecord(
            zeroUser,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var windowPrefs = new ReviewPreferencesRecord(
            windowUser,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: "UTC",
            reminderHourLocal: 18,
            pushRemindersEnabled: true);

        var subZero = CreatePushSubscription(zeroUser, "https://web.push.apple.com/zero");
        var subWindow = CreatePushSubscription(windowUser, "https://web.push.apple.com/window");
        var pushRepo = new InMemoryPushSubscriptionRepository([subZero, subWindow]);
        var pushSender = new FakeWebPushSender();
        var dispatchRepo = new InMemoryDispatchRepository();

        var service = CreateService(
            [zeroPrefs, windowPrefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>>
            {
                [zeroUser] = [],
                [windowUser] = [CreateDueCandidate(windowUser, Guid.NewGuid(), "Topic", null, null, FixedUtcNow.AddHours(-1), SchedulingCardState.Review)]
            },
            dispatchRepo,
            new UnavailableReviewReminderSender(),
            FixedUtcNow,
            pushSender,
            pushRepo);

        var result = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(1, result.SkippedZeroDueCount);
        Assert.Equal(1, result.SkippedOutsideWindowCount);
        Assert.Equal(0, result.PushSentCount);
        Assert.Empty(pushSender.SentPayloads);
        Assert.Empty(dispatchRepo.Claims);
    }

    [Fact]
    public async Task ReleasesPushClaimWhenCanceledBeforeAnyDeviceSucceeds()
    {
        var userId = "user-push-cancel";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var candidate = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Cancel Topic",
            null,
            null,
            FixedUtcNow.AddHours(-1),
            SchedulingCardState.Review);

        var sub = CreatePushSubscription(userId, "https://web.push.apple.com/cancel");
        var pushRepo = new InMemoryPushSubscriptionRepository([sub]);
        var cts = new CancellationTokenSource();
        var pushSender = new CancelingWebPushSender(cts);
        var dispatchRepo = new InMemoryDispatchRepository();

        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [candidate] },
            dispatchRepo,
            new UnavailableReviewReminderSender(),
            FixedUtcNow,
            pushSender,
            pushRepo);

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.DispatchAsync(cts.Token));
        Assert.Empty(dispatchRepo.Claims);
    }

    private sealed class CancelingWebPushSender(CancellationTokenSource cts) : IWebPushReminderSender
    {
        public Task<WebPushDeliveryResult> SendAsync(
            PersonalLearning.Domain.Notifications.PushSubscriptionRecord subscription,
            WebPushReminderPayload payload,
            CancellationToken cancellationToken)
        {
            cts.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new WebPushDeliveryResult(WebPushDeliveryStatus.Sent, 201));
        }
    }

    private static ReviewReminderDispatchService CreateService(
        IReadOnlyList<ReviewPreferencesRecord> optedInPreferences,
        IReadOnlyDictionary<string, IReadOnlyList<ReviewSelectionCandidate>> candidatesByUser,
        IReviewReminderDispatchRepository dispatchRepository,
        IReviewReminderSender sender,
        DateTimeOffset utcNow,
        IWebPushReminderSender? webPushSender = null,
        IPushSubscriptionRepository? pushSubscriptionRepository = null) =>
        new(
            new FakePreferencesRepository(optedInPreferences),
            dispatchRepository,
            new FakeSessionRepository(candidatesByUser),
            new FakeSchedulingEngine(),
            sender,
            webPushSender ?? new UnavailableWebPushReminderSender(),
            pushSubscriptionRepository ?? new InMemoryPushSubscriptionRepository([]),
            new ReviewReminderDispatchOptions(ReviewUrl),
            new FixedTimeProvider(utcNow));

    private static PersonalLearning.Domain.Notifications.PushSubscriptionRecord CreatePushSubscription(
        string userId,
        string endpoint) =>
        new(
            Guid.NewGuid(),
            userId,
            endpoint,
            "BEl62iUYgUivxIkv69yViEuiBIa-Ib9-SkvMeAtA3LFgDzkrxZJjSgSnfckjBJuBkr3qBUYIHBQFLXYp5Nksh8U",
            "tBHItJI5svbpez7KI4CCXg",
            "Test Browser",
            FixedUtcNow,
            FixedUtcNow);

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
        public HashSet<(string UserId, DateOnly DispatchDate, string Channel)> Claims { get; } = [];

        public Task<bool> TryClaimDispatchAsync(ReviewReminderDispatch dispatch, CancellationToken cancellationToken) =>
            Task.FromResult(Claims.Add((dispatch.UserId, dispatch.DispatchDate, dispatch.Channel)));

        public Task ReleaseClaimAsync(string userId, DateOnly dispatchDate, string channel, CancellationToken cancellationToken)
        {
            Claims.Remove((userId, dispatchDate, channel));
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryPushSubscriptionRepository(
        IEnumerable<PersonalLearning.Domain.Notifications.PushSubscriptionRecord> initial)
        : IPushSubscriptionRepository
    {
        public List<PersonalLearning.Domain.Notifications.PushSubscriptionRecord> Subscriptions { get; } = [.. initial];

        public Task<IReadOnlyList<PersonalLearning.Domain.Notifications.PushSubscriptionRecord>> ListByUserAsync(
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PersonalLearning.Domain.Notifications.PushSubscriptionRecord>>(
                Subscriptions.Where(s => s.UserId == userId).ToArray());

        public Task<PersonalLearning.Domain.Notifications.PushSubscriptionRecord?> FindByEndpointAsync(
            string userId,
            string endpoint,
            CancellationToken cancellationToken) =>
            Task.FromResult(Subscriptions.FirstOrDefault(s => s.UserId == userId && s.Endpoint == endpoint));

        public Task<int> CountByUserAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(Subscriptions.Count(s => s.UserId == userId));

        public Task AddAsync(
            PersonalLearning.Domain.Notifications.PushSubscriptionRecord subscription,
            CancellationToken cancellationToken)
        {
            Subscriptions.Add(subscription);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(
            PersonalLearning.Domain.Notifications.PushSubscriptionRecord subscription,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task MarkUsedAsync(string userId, Guid id, DateTimeOffset usedAt, CancellationToken cancellationToken)
        {
            var match = Subscriptions.FirstOrDefault(s => s.UserId == userId && s.Id == id);
            match?.MarkUsed(usedAt);
            return Task.CompletedTask;
        }

        public Task<bool> DeleteAsync(string userId, Guid id, CancellationToken cancellationToken)
        {
            var removed = Subscriptions.RemoveAll(s => s.UserId == userId && s.Id == id);
            return Task.FromResult(removed > 0);
        }
    }

    private sealed class FakeWebPushSender : IWebPushReminderSender
    {
        public Dictionary<string, WebPushDeliveryResult> ResultsByEndpoint { get; } = [];

        public List<(PersonalLearning.Domain.Notifications.PushSubscriptionRecord Subscription, WebPushReminderPayload Payload)> SentPayloads { get; } = [];

        public Task<WebPushDeliveryResult> SendAsync(
            PersonalLearning.Domain.Notifications.PushSubscriptionRecord subscription,
            WebPushReminderPayload payload,
            CancellationToken cancellationToken)
        {
            if (ResultsByEndpoint.TryGetValue(subscription.Endpoint, out var configuredResult))
            {
                return Task.FromResult(configuredResult);
            }

            SentPayloads.Add((subscription, payload));
            return Task.FromResult(new WebPushDeliveryResult(WebPushDeliveryStatus.Sent, 201));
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
            CancellationToken cancellationToken,
            ReviewSessionLaunchScope? scope = null) =>
            throw new NotImplementedException();

        public Task<ReviewSession?> EndAsync(
            Guid sessionId,
            string userId,
            DateTimeOffset endedAt,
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

        public IReadOnlyDictionary<SchedulingRating, SchedulingState> PreviewRatings(
            SchedulingState state,
            DateTimeOffset now,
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
