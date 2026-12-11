using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.Notifications;

public sealed record ReviewReminderDispatchOptions(
    Uri ReviewUrl,
    int MaxTopicsInDigest = 5);

public sealed record ReviewReminderDispatchResult(
    DateTimeOffset ExecutedAtUtc,
    int OptedInUsersChecked,
    int SentCount,
    int SkippedZeroDueCount,
    int SkippedOutsideWindowCount,
    int SkippedAlreadyDispatchedCount,
    int FailedCount,
    int PushSentCount = 0,
    int PushPrunedCount = 0,
    int PushFailedCount = 0);

public sealed class ReviewReminderDispatchService(
    IReviewPreferencesRepository preferencesRepository,
    IReviewReminderDispatchRepository dispatchRepository,
    IReviewSessionRepository sessionRepository,
    ISchedulingEngine schedulingEngine,
    IReviewReminderSender reminderSender,
    IWebPushReminderSender webPushSender,
    IPushSubscriptionRepository pushSubscriptionRepository,
    ReviewReminderDispatchOptions options,
    TimeProvider timeProvider)
{
    public const int QuietHoursStartLocalHour = 22;

    public async Task<ReviewReminderDispatchResult> DispatchAsync(CancellationToken cancellationToken)
    {
        if (!reminderSender.IsConfigured && !webPushSender.IsConfigured)
        {
            throw new ReviewReminderDeliveryUnavailableException(
                "Neither email nor Web Push reminder delivery is configured.");
        }

        var utcNow = timeProvider.GetUtcNow().ToUniversalTime();
        var optedInPreferences = await preferencesRepository.GetOptedInPreferencesAsync(cancellationToken);

        var sentCount = 0;
        var skippedZeroDueCount = 0;
        var skippedOutsideWindowCount = 0;
        var skippedAlreadyDispatchedCount = 0;
        var failedCount = 0;
        var pushSentCount = 0;
        var pushPrunedCount = 0;
        var pushFailedCount = 0;

        foreach (var preferences in optedInPreferences)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var emailEligible = preferences.EmailRemindersEnabled &&
                                !string.IsNullOrWhiteSpace(preferences.ReminderEmail) &&
                                reminderSender.IsConfigured;
            var pushEligible = preferences.PushRemindersEnabled &&
                               webPushSender.IsConfigured;

            if (!emailEligible && !pushEligible)
            {
                continue;
            }

            var timeZone = ResolveTimeZone(preferences.ReminderTimeZone);
            var localNow = TimeZoneInfo.ConvertTime(utcNow, timeZone);
            if (!IsWithinActiveReminderWindow(localNow.Hour, preferences.ReminderHourLocal))
            {
                skippedOutsideWindowCount++;
                continue;
            }

            var context = await sessionRepository.GetSelectionContextAsync(
                preferences.UserId,
                utcNow,
                cancellationToken);
            var (summary, latestDueAt) = ReviewSessionService.BuildDueSummaryWithLatestDue(
                context,
                preferences,
                utcNow,
                schedulingEngine);

            if (summary.TotalDueCount <= 0 || latestDueAt is null)
            {
                skippedZeroDueCount++;
                continue;
            }

            var dispatchDate = DateOnly.FromDateTime(localNow.DateTime);
            var userEmailSent = false;
            var userPushSent = false;
            var userAlreadyDispatched = false;

            if (emailEligible)
            {
                var topTopics = summary.Topics
                    .Take(Math.Max(1, options.MaxTopicsInDigest))
                    .Select(topic => new ReviewReminderDigestTopic(
                        topic.ConceptName,
                        topic.Subject,
                        topic.Topic,
                        topic.DueCount,
                        topic.OverdueCount))
                    .ToArray();

                var emailDispatchRecord = new ReviewReminderDispatch(
                    Guid.NewGuid(),
                    preferences.UserId,
                    dispatchDate,
                    summary.TotalDueCount,
                    summary.OverdueCount,
                    topTopics.Length,
                    utcNow,
                    ReviewReminderDispatch.EmailChannel,
                    latestDueAt.Value);

                var claimed = await dispatchRepository.TryClaimDispatchAsync(emailDispatchRecord, cancellationToken);
                if (!claimed)
                {
                    userAlreadyDispatched = true;
                }
                else
                {
                    var message = new ReviewReminderMessage(
                        preferences.ReminderEmail!,
                        summary.TotalDueCount,
                        summary.OverdueCount,
                        topTopics,
                        options.ReviewUrl);

                    try
                    {
                        await reminderSender.SendAsync(message, cancellationToken);
                        sentCount++;
                        userEmailSent = true;
                    }
                    catch (ReviewReminderDeliveryUnavailableException)
                    {
                        await TryReleaseClaimAsync(
                            emailDispatchRecord.Id,
                            preferences.UserId,
                            cancellationToken);
                        if (!webPushSender.IsConfigured)
                        {
                            throw;
                        }

                        failedCount++;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        await TryReleaseClaimAsync(
                            emailDispatchRecord.Id,
                            preferences.UserId,
                            CancellationToken.None);
                        throw;
                    }
                    catch
                    {
                        await TryReleaseClaimAsync(
                            emailDispatchRecord.Id,
                            preferences.UserId,
                            cancellationToken);
                        failedCount++;
                    }
                }
            }

            if (pushEligible)
            {
                var subscriptions = await pushSubscriptionRepository.ListByUserAsync(
                    preferences.UserId,
                    cancellationToken);

                if (subscriptions.Count > 0)
                {
                    var pushDispatchRecord = new ReviewReminderDispatch(
                        Guid.NewGuid(),
                        preferences.UserId,
                        dispatchDate,
                        summary.TotalDueCount,
                        summary.OverdueCount,
                        summary.Topics.Count,
                        utcNow,
                        ReviewReminderDispatch.PushChannel,
                        latestDueAt.Value);

                    var claimed = await dispatchRepository.TryClaimDispatchAsync(pushDispatchRecord, cancellationToken);
                    if (!claimed)
                    {
                        userAlreadyDispatched = true;
                    }
                    else
                    {
                        var payload = WebPushReminderPayloadFormatter.Format(
                            summary.TotalDueCount,
                            summary.OverdueCount,
                            summary.Topics.Count,
                            options.ReviewUrl,
                            dispatchDate,
                            latestDueAt.Value);

                        try
                        {
                            foreach (var subscription in subscriptions)
                            {
                                cancellationToken.ThrowIfCancellationRequested();

                                WebPushDeliveryResult deliveryResult;
                                try
                                {
                                    deliveryResult = await webPushSender.SendAsync(
                                        subscription,
                                        payload,
                                        cancellationToken);
                                }
                                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                                {
                                    throw;
                                }
                                catch
                                {
                                    deliveryResult = new WebPushDeliveryResult(WebPushDeliveryStatus.Failed);
                                }

                                switch (deliveryResult.Status)
                                {
                                    case WebPushDeliveryStatus.Sent:
                                        userPushSent = true;
                                        pushSentCount++;
                                        await pushSubscriptionRepository.MarkUsedAsync(
                                            preferences.UserId,
                                            subscription.Id,
                                            utcNow,
                                            cancellationToken);
                                        break;
                                    case WebPushDeliveryStatus.SubscriptionGone:
                                        await pushSubscriptionRepository.DeleteAsync(
                                            preferences.UserId,
                                            subscription.Id,
                                            cancellationToken);
                                        pushPrunedCount++;
                                        break;
                                    case WebPushDeliveryStatus.Failed:
                                    case WebPushDeliveryStatus.Unavailable:
                                    default:
                                        pushFailedCount++;
                                        break;
                                }
                            }
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            if (!userPushSent)
                            {
                                await TryReleaseClaimAsync(
                                    pushDispatchRecord.Id,
                                    preferences.UserId,
                                    CancellationToken.None);
                            }

                            throw;
                        }

                        if (!userPushSent)
                        {
                            await TryReleaseClaimAsync(
                                pushDispatchRecord.Id,
                                preferences.UserId,
                                cancellationToken);
                        }
                    }
                }
            }

            if (userAlreadyDispatched && !userEmailSent && !userPushSent)
            {
                skippedAlreadyDispatchedCount++;
            }
        }

        return new ReviewReminderDispatchResult(
            utcNow,
            optedInPreferences.Count,
            sentCount,
            skippedZeroDueCount,
            skippedOutsideWindowCount,
            skippedAlreadyDispatchedCount,
            failedCount,
            pushSentCount,
            pushPrunedCount,
            pushFailedCount);
    }

    internal static bool IsWithinActiveReminderWindow(int localHour, int reminderHourLocal)
    {
        if (reminderHourLocal >= QuietHoursStartLocalHour)
        {
            return localHour == reminderHourLocal;
        }

        return localHour >= reminderHourLocal && localHour < QuietHoursStartLocalHour;
    }

    private async Task TryReleaseClaimAsync(
        Guid dispatchId,
        string userId,
        CancellationToken cancellationToken)
    {
        try
        {
            await dispatchRepository.ReleaseClaimAsync(dispatchId, userId, cancellationToken);
        }
        catch
        {
            // Best-effort cleanup so a transient send failure does not mask the outer result.
        }
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var timeZone))
        {
            return timeZone;
        }

        return TimeZoneInfo.Utc;
    }
}
