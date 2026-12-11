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
        Assert.Contains("1 item ready for recall (1 overdue)", formatted.Subject);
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
        // Pre-claim email only for today at the current watermark.
        dispatchRepo.Claims.Add(new ReviewReminderDispatch(
            Guid.NewGuid(),
            userId,
            DateOnly.FromDateTime(FixedUtcNow.UtcDateTime),
            1,
            0,
            1,
            FixedUtcNow,
            ReviewReminderDispatch.EmailChannel,
            FixedUtcNow.AddHours(-2)));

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

    [Fact]
    public async Task SuppressesNotificationWhenOnlyFuture24hNewOrDailyCappedNewItemsExist()
    {
        var futureUser = "user-future-new";
        var cappedUser = "user-capped-new";
        var conceptId = Guid.NewGuid();
        var prefsFuture = new ReviewPreferencesRecord(
            futureUser,
            emailRemindersEnabled: true,
            reminderEmail: "future@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);
        var prefsCapped = new ReviewPreferencesRecord(
            cappedUser,
            maximumNewItemsPerUtcDay: 1,
            emailRemindersEnabled: true,
            reminderEmail: "capped@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);

        var presentedTodayId = Guid.NewGuid();
        var futureNew = CreateNewCandidate(conceptId, "Future Concept", FixedUtcNow.AddHours(-1), FixedUtcNow.AddHours(23));
        var cappedNew = CreateNewCandidate(conceptId, "Capped Concept", FixedUtcNow.AddDays(-2), FixedUtcNow.AddHours(-2));

        var sender = new FakeReminderSender();
        var pushSender = new FakeWebPushSender();
        var pushRepo = new InMemoryPushSubscriptionRepository([
            CreatePushSubscription(futureUser, "https://web.push.apple.com/future"),
            CreatePushSubscription(cappedUser, "https://web.push.apple.com/capped")
        ]);
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefsFuture, prefsCapped],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>>
            {
                [futureUser] = [futureNew],
                [cappedUser] = [cappedNew]
            },
            dispatchRepo,
            sender,
            new MutableTimeProvider(FixedUtcNow),
            pushSender,
            pushRepo,
            new Dictionary<string, IReadOnlySet<Guid>>
            {
                [cappedUser] = new HashSet<Guid> { presentedTodayId }
            });

        var result = await service.DispatchAsync(CancellationToken.None);

        Assert.Equal(2, result.SkippedZeroDueCount);
        Assert.Equal(0, result.SentCount);
        Assert.Equal(0, result.PushSentCount);
        Assert.Empty(sender.SentMessages);
        Assert.Empty(pushSender.SentPayloads);
        Assert.Empty(dispatchRepo.Claims);
    }

    [Fact]
    public async Task DispatchesFreshNotificationLaterSameDayWhenNewItemCrossesDueAndSkipsSubsequentTicks()
    {
        var userId = "user-same-day-watermark";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "watermark@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9,
            pushRemindersEnabled: true);

        var morningDue = new DateTimeOffset(2026, 12, 11, 8, 30, 0, TimeSpan.Zero);
        var afternoonDue = new DateTimeOffset(2026, 12, 11, 16, 0, 0, TimeSpan.Zero);

        var item1 = CreateDueCandidate(
            userId,
            Guid.NewGuid(),
            "Morning Concept",
            "Science",
            "Physics",
            morningDue,
            SchedulingCardState.Review);
        var item2 = CreateNewCandidate(
            Guid.NewGuid(),
            "Afternoon Concept",
            afternoonDue.AddHours(-24),
            afternoonDue);

        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 11, 9, 17, 0, TimeSpan.Zero));
        var emailSender = new FakeReminderSender();
        var pushSender = new FakeWebPushSender();
        var pushRepo = new InMemoryPushSubscriptionRepository([
            CreatePushSubscription(userId, "https://web.push.apple.com/watermark-1")
        ]);
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [item1, item2] },
            dispatchRepo,
            emailSender,
            timeProvider,
            pushSender,
            pushRepo);

        // Tick 1 (09:17): item1 due (08:30), item2 still future (16:00) -> sent.
        var tick1 = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, tick1.SentCount);
        Assert.Equal(1, tick1.PushSentCount);
        Assert.Equal(0, tick1.SkippedAlreadyDispatchedCount);
        Assert.Single(emailSender.SentMessages);
        Assert.Equal(1, emailSender.SentMessages[0].TotalDueCount);
        var morningPush = Assert.Single(pushSender.SentPayloads);
        Assert.Equal(1, morningPush.Payload.DueCount);

        // Tick 2 (12:17): same due items -> skipped.
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 11, 12, 17, 0, TimeSpan.Zero);
        var tick2 = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(0, tick2.SentCount);
        Assert.Equal(0, tick2.PushSentCount);
        Assert.Equal(1, tick2.SkippedAlreadyDispatchedCount);

        // Tick 3 (16:17): item2 crossed Due (16:00 > 08:30) -> fresh email & push sent.
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 11, 16, 17, 0, TimeSpan.Zero);
        var tick3 = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, tick3.SentCount);
        Assert.Equal(1, tick3.PushSentCount);
        Assert.Equal(0, tick3.SkippedAlreadyDispatchedCount);
        Assert.Equal(2, emailSender.SentMessages.Count);
        Assert.Equal(2, emailSender.SentMessages[1].TotalDueCount);
        Assert.Equal(2, pushSender.SentPayloads.Count);
        Assert.Equal(2, pushSender.SentPayloads[1].Payload.DueCount);
        Assert.NotEqual(pushSender.SentPayloads[0].Payload.Tag, pushSender.SentPayloads[1].Payload.Tag);

        // Tick 4 (17:17): no newly due items since 16:00 -> skipped.
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 11, 17, 17, 0, TimeSpan.Zero);
        var tick4 = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(0, tick4.SentCount);
        Assert.Equal(0, tick4.PushSentCount);
        Assert.Equal(1, tick4.SkippedAlreadyDispatchedCount);
        Assert.Equal(4, dispatchRepo.Claims.Count); // 2 email + 2 push
    }

    [Fact]
    public async Task SuppressesNotificationsDuringOvernightQuietHoursAndSendsNextDayOverdueFollowUp()
    {
        var userId = "user-quiet-hours";
        var latePrefUser = "user-late-pref";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "quiet@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9);
        var latePrefs = new ReviewPreferencesRecord(
            latePrefUser,
            emailRemindersEnabled: true,
            reminderEmail: "late@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 22);

        var dueAt = new DateTimeOffset(2026, 12, 11, 21, 30, 0, TimeSpan.Zero);
        var candidate1 = CreateDueCandidate(userId, Guid.NewGuid(), "Quiet Concept", null, null, dueAt, SchedulingCardState.Review);
        var candidate2 = CreateDueCandidate(latePrefUser, Guid.NewGuid(), "Late Concept", null, null, dueAt, SchedulingCardState.Review);

        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 11, 22, 17, 0, TimeSpan.Zero));
        var sender = new FakeReminderSender();
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs, latePrefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>>
            {
                [userId] = [candidate1],
                [latePrefUser] = [candidate2]
            },
            dispatchRepo,
            sender,
            timeProvider);

        // 22:17: userId (pref 9) is in quiet hours (>= 22), latePrefUser (pref 22) is in its configured hour.
        var lateEvening = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, lateEvening.SkippedOutsideWindowCount);
        Assert.Equal(1, lateEvening.SentCount);
        Assert.Equal("late@example.test", Assert.Single(sender.SentMessages).RecipientEmail);

        // 23:17: both outside window (userId in quiet hours; latePrefUser past hour 22).
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 11, 23, 17, 0, TimeSpan.Zero);
        var midnightApproach = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(2, midnightApproach.SkippedOutsideWindowCount);
        Assert.Equal(0, midnightApproach.SentCount);

        // Next day 08:17: before ReminderHourLocal (9 and 22).
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 12, 8, 17, 0, TimeSpan.Zero);
        var earlyMorning = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(2, earlyMorning.SkippedOutsideWindowCount);
        Assert.Equal(0, earlyMorning.SentCount);

        // Next day 09:17: userId receives one next-day overdue follow-up.
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 12, 9, 17, 0, TimeSpan.Zero);
        var morning = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, morning.SentCount);
        Assert.Equal(1, morning.SkippedOutsideWindowCount);

        // Next day 10:17: userId is not spammed again on the same day.
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 12, 10, 17, 0, TimeSpan.Zero);
        var midMorning = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(0, midMorning.SentCount);
        Assert.Equal(1, midMorning.SkippedAlreadyDispatchedCount);
        Assert.Equal(1, midMorning.SkippedOutsideWindowCount);
    }

    [Fact]
    public async Task TransientFailureOnLaterSameDayDispatchReleasesOnlyFailedClaimAndPreservesEarlierClaim()
    {
        var userId = "user-partial-retry";
        var prefs = new ReviewPreferencesRecord(
            userId,
            emailRemindersEnabled: true,
            reminderEmail: "retry2@example.test",
            reminderTimeZone: "UTC",
            reminderHourLocal: 9);

        var morningDue = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);
        var afternoonDue = new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero);
        var item1 = CreateDueCandidate(userId, Guid.NewGuid(), "First", null, null, morningDue, SchedulingCardState.Review);
        var item2 = CreateNewCandidate(Guid.NewGuid(), "Second", afternoonDue.AddHours(-24), afternoonDue);

        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 11, 9, 17, 0, TimeSpan.Zero));
        var sender = new FakeReminderSender();
        var dispatchRepo = new InMemoryDispatchRepository();
        var service = CreateService(
            [prefs],
            new Dictionary<string, IReadOnlyList<ReviewSelectionCandidate>> { [userId] = [item1, item2] },
            dispatchRepo,
            sender,
            timeProvider);

        var first = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, first.SentCount);
        var morningClaim = Assert.Single(dispatchRepo.Claims);

        // Afternoon item becomes due, but SMTP transiently fails.
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 11, 15, 17, 0, TimeSpan.Zero);
        sender.ThrowOnNextSend = true;
        var failed = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(0, failed.SentCount);
        Assert.Equal(1, failed.FailedCount);
        var survivingClaim = Assert.Single(dispatchRepo.Claims);
        Assert.Equal(morningClaim.Id, survivingClaim.Id);

        // Next tick retries afternoon dispatch and succeeds without re-notifying morning-only watermark.
        sender.ThrowOnNextSend = false;
        timeProvider.UtcNow = new DateTimeOffset(2026, 12, 11, 16, 17, 0, TimeSpan.Zero);
        var recovered = await service.DispatchAsync(CancellationToken.None);
        Assert.Equal(1, recovered.SentCount);
        Assert.Equal(0, recovered.FailedCount);
        Assert.Equal(2, dispatchRepo.Claims.Count);
        Assert.Equal(2, sender.SentMessages.Count);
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
        IPushSubscriptionRepository? pushSubscriptionRepository = null,
        IReadOnlyDictionary<string, IReadOnlySet<Guid>>? newItemsPresentedTodayByUser = null) =>
        CreateService(
            optedInPreferences,
            candidatesByUser,
            dispatchRepository,
            sender,
            new MutableTimeProvider(utcNow),
            webPushSender,
            pushSubscriptionRepository,
            newItemsPresentedTodayByUser);

    private static ReviewReminderDispatchService CreateService(
        IReadOnlyList<ReviewPreferencesRecord> optedInPreferences,
        IReadOnlyDictionary<string, IReadOnlyList<ReviewSelectionCandidate>> candidatesByUser,
        IReviewReminderDispatchRepository dispatchRepository,
        IReviewReminderSender sender,
        TimeProvider timeProvider,
        IWebPushReminderSender? webPushSender = null,
        IPushSubscriptionRepository? pushSubscriptionRepository = null,
        IReadOnlyDictionary<string, IReadOnlySet<Guid>>? newItemsPresentedTodayByUser = null) =>
        new(
            new FakePreferencesRepository(optedInPreferences),
            dispatchRepository,
            new FakeSessionRepository(candidatesByUser, newItemsPresentedTodayByUser),
            new FakeSchedulingEngine(),
            sender,
            webPushSender ?? new UnavailableWebPushReminderSender(),
            pushSubscriptionRepository ?? new InMemoryPushSubscriptionRepository([]),
            new ReviewReminderDispatchOptions(ReviewUrl),
            timeProvider);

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

    private static ReviewSelectionCandidate CreateNewCandidate(
        Guid conceptId,
        string conceptName,
        DateTimeOffset createdAt,
        DateTimeOffset dueAt)
    {
        var itemId = Guid.NewGuid();
        var schedulingState = new SchedulingState(
            itemId,
            SchedulingCardState.New,
            Step: null,
            Stability: null,
            Difficulty: null,
            Due: dueAt,
            LastReview: null);

        return new ReviewSelectionCandidate(
            itemId,
            "New question prompt?",
            RetrievalExerciseType.Recall,
            IsActive: true,
            CreatedAt: createdAt,
            SchedulingState: schedulingState,
            Subject: null,
            Topic: null,
            Concepts: [new ReviewSelectionCandidateConcept(conceptId, conceptName)]);
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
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
        private readonly object _gate = new();

        public List<ReviewReminderDispatch> Claims { get; } = [];

        public Task<bool> TryClaimDispatchAsync(ReviewReminderDispatch dispatch, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                var alreadyCovered = Claims.Any(existing =>
                    existing.UserId == dispatch.UserId &&
                    existing.DispatchDate == dispatch.DispatchDate &&
                    existing.Channel == dispatch.Channel &&
                    existing.LatestDueAtNotified >= dispatch.LatestDueAtNotified);

                if (alreadyCovered)
                {
                    return Task.FromResult(false);
                }

                Claims.Add(dispatch);
                return Task.FromResult(true);
            }
        }

        public Task ReleaseClaimAsync(Guid dispatchId, string userId, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                Claims.RemoveAll(existing => existing.Id == dispatchId && existing.UserId == userId);
            }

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
        IReadOnlyDictionary<string, IReadOnlyList<ReviewSelectionCandidate>> candidatesByUser,
        IReadOnlyDictionary<string, IReadOnlySet<Guid>>? newItemsPresentedTodayByUser = null)
        : IReviewSessionRepository
    {
        public Task<ReviewSelectionContext> GetSelectionContextAsync(
            string userId,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken)
        {
            candidatesByUser.TryGetValue(userId, out var candidates);
            IReadOnlySet<Guid> presentedToday = newItemsPresentedTodayByUser is not null &&
                newItemsPresentedTodayByUser.TryGetValue(userId, out var set)
                    ? set
                    : new HashSet<Guid>();
            return Task.FromResult(new ReviewSelectionContext(candidates ?? [], presentedToday));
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
