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
    int FailedCount);

public sealed class ReviewReminderDispatchService(
    IReviewPreferencesRepository preferencesRepository,
    IReviewReminderDispatchRepository dispatchRepository,
    IReviewSessionRepository sessionRepository,
    ISchedulingEngine schedulingEngine,
    IReviewReminderSender reminderSender,
    ReviewReminderDispatchOptions options,
    TimeProvider timeProvider)
{
    public async Task<ReviewReminderDispatchResult> DispatchAsync(CancellationToken cancellationToken)
    {
        if (!reminderSender.IsConfigured)
        {
            throw new ReviewReminderDeliveryUnavailableException();
        }

        var utcNow = timeProvider.GetUtcNow().ToUniversalTime();
        var optedInPreferences = await preferencesRepository.GetOptedInPreferencesAsync(cancellationToken);

        var sentCount = 0;
        var skippedZeroDueCount = 0;
        var skippedOutsideWindowCount = 0;
        var skippedAlreadyDispatchedCount = 0;
        var failedCount = 0;

        foreach (var preferences in optedInPreferences)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!preferences.EmailRemindersEnabled || string.IsNullOrWhiteSpace(preferences.ReminderEmail))
            {
                continue;
            }

            var timeZone = ResolveTimeZone(preferences.ReminderTimeZone);
            var localNow = TimeZoneInfo.ConvertTime(utcNow, timeZone);
            if (localNow.Hour < preferences.ReminderHourLocal)
            {
                skippedOutsideWindowCount++;
                continue;
            }

            var context = await sessionRepository.GetSelectionContextAsync(
                preferences.UserId,
                utcNow,
                cancellationToken);
            var summary = ReviewSessionService.BuildDueSummary(
                context,
                preferences,
                utcNow,
                schedulingEngine);

            if (summary.TotalDueCount <= 0)
            {
                skippedZeroDueCount++;
                continue;
            }

            var dispatchDate = DateOnly.FromDateTime(localNow.DateTime);
            var topTopics = summary.Topics
                .Take(Math.Max(1, options.MaxTopicsInDigest))
                .Select(topic => new ReviewReminderDigestTopic(
                    topic.ConceptName,
                    topic.Subject,
                    topic.Topic,
                    topic.DueCount,
                    topic.OverdueCount))
                .ToArray();

            var dispatchRecord = new ReviewReminderDispatch(
                Guid.NewGuid(),
                preferences.UserId,
                dispatchDate,
                summary.TotalDueCount,
                summary.OverdueCount,
                topTopics.Length,
                utcNow);

            var claimed = await dispatchRepository.TryClaimDispatchAsync(dispatchRecord, cancellationToken);
            if (!claimed)
            {
                skippedAlreadyDispatchedCount++;
                continue;
            }

            var message = new ReviewReminderMessage(
                preferences.ReminderEmail,
                summary.TotalDueCount,
                summary.OverdueCount,
                topTopics,
                options.ReviewUrl);

            try
            {
                await reminderSender.SendAsync(message, cancellationToken);
                sentCount++;
            }
            catch (ReviewReminderDeliveryUnavailableException)
            {
                await TryReleaseClaimAsync(preferences.UserId, dispatchDate, cancellationToken);
                throw;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await TryReleaseClaimAsync(preferences.UserId, dispatchDate, CancellationToken.None);
                throw;
            }
            catch
            {
                await TryReleaseClaimAsync(preferences.UserId, dispatchDate, cancellationToken);
                failedCount++;
            }
        }

        return new ReviewReminderDispatchResult(
            utcNow,
            optedInPreferences.Count,
            sentCount,
            skippedZeroDueCount,
            skippedOutsideWindowCount,
            skippedAlreadyDispatchedCount,
            failedCount);
    }

    private async Task TryReleaseClaimAsync(
        string userId,
        DateOnly dispatchDate,
        CancellationToken cancellationToken)
    {
        try
        {
            await dispatchRepository.ReleaseClaimAsync(userId, dispatchDate, cancellationToken);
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
