using System.Net.Mail;
using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewPreferences;

public sealed class ReviewPreferencesService(
    ICurrentUser currentUser,
    IReviewPreferencesRepository repository,
    double defaultDesiredRetention = ReviewPreferencesRecord.DefaultDesiredRetention)
{
    public const int MinimumTargetDurationMinutes = 1;
    public const int MaximumTargetDurationMinutes = 120;
    public const int MinimumDueItemsPerSession = 1;
    public const int MaximumDueItemsPerSession = 100;
    public const int MinimumNewItemsPerUtcDay = 0;
    public const int MaximumNewItemsPerUtcDay = 50;
    public const double MinimumDesiredRetention = 0.7;
    public const double MaximumDesiredRetention = 0.99;
    public const int MinimumReminderHourLocal = 0;
    public const int MaximumReminderHourLocal = 23;
    public const int MaxReminderEmailLength = 320;
    public const int MaxReminderTimeZoneLength = 100;

    private readonly double _defaultDesiredRetention = ValidateDefaultDesiredRetention(defaultDesiredRetention);

    public async Task<ReviewPreferencesRecord> GetAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Subject;
        return await repository.GetAsync(userId, cancellationToken)
            ?? new ReviewPreferencesRecord(userId, desiredRetention: _defaultDesiredRetention);
    }

    public Task<ReviewPreferencesRecord> UpdateAsync(
        int targetDurationMinutes,
        int maximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay,
        double desiredRetention,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            targetDurationMinutes,
            maximumDueItemsPerSession,
            maximumNewItemsPerUtcDay,
            desiredRetention,
            emailRemindersEnabled: false,
            reminderEmail: null,
            reminderTimeZone: ReviewPreferencesRecord.DefaultReminderTimeZone,
            reminderHourLocal: ReviewPreferencesRecord.DefaultReminderHourLocal,
            cancellationToken,
            pushRemindersEnabled: false);

    public async Task<ReviewPreferencesRecord> UpdateAsync(
        int targetDurationMinutes,
        int maximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay,
        double desiredRetention,
        bool emailRemindersEnabled,
        string? reminderEmail,
        string? reminderTimeZone,
        int reminderHourLocal,
        CancellationToken cancellationToken,
        bool pushRemindersEnabled = false)
    {
        if (targetDurationMinutes is < MinimumTargetDurationMinutes or > MaximumTargetDurationMinutes ||
            maximumDueItemsPerSession is < MinimumDueItemsPerSession or > MaximumDueItemsPerSession ||
            maximumNewItemsPerUtcDay is < MinimumNewItemsPerUtcDay or > MaximumNewItemsPerUtcDay ||
            !double.IsFinite(desiredRetention) ||
            desiredRetention is < MinimumDesiredRetention or > MaximumDesiredRetention ||
            reminderHourLocal is < MinimumReminderHourLocal or > MaximumReminderHourLocal)
        {
            throw new InvalidReviewPreferencesException();
        }

        var normalizedEmail = NormalizeAndValidateEmail(reminderEmail, emailRemindersEnabled);
        var normalizedTimeZone = NormalizeAndValidateTimeZone(reminderTimeZone);

        var preferences = new ReviewPreferencesRecord(
            currentUser.Subject,
            targetDurationMinutes,
            maximumDueItemsPerSession,
            maximumNewItemsPerUtcDay,
            desiredRetention,
            emailRemindersEnabled,
            normalizedEmail,
            normalizedTimeZone,
            reminderHourLocal,
            pushRemindersEnabled);
        await repository.UpsertAsync(preferences, cancellationToken);
        return preferences;
    }

    private static string? NormalizeAndValidateEmail(string? reminderEmail, bool emailRemindersEnabled)
    {
        var trimmed = string.IsNullOrWhiteSpace(reminderEmail) ? null : reminderEmail.Trim();
        if (trimmed is null)
        {
            if (emailRemindersEnabled)
            {
                throw new InvalidReviewPreferencesException(
                    "A valid reminder email address is required when daily email reminders are enabled.");
            }

            return null;
        }

        if (trimmed.Length > MaxReminderEmailLength ||
            trimmed.Any(char.IsWhiteSpace) ||
            !MailAddress.TryCreate(trimmed, out var parsed) ||
            !string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase) ||
            !trimmed.Contains('.', StringComparison.Ordinal))
        {
            throw new InvalidReviewPreferencesException(
                "Reminder email must be a valid email address.");
        }

        return trimmed;
    }

    private static string NormalizeAndValidateTimeZone(string? reminderTimeZone)
    {
        var trimmed = string.IsNullOrWhiteSpace(reminderTimeZone)
            ? ReviewPreferencesRecord.DefaultReminderTimeZone
            : reminderTimeZone.Trim();
        if (trimmed.Length > MaxReminderTimeZoneLength ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out _))
        {
            throw new InvalidReviewPreferencesException(
                "Reminder timezone must be a valid timezone identifier (for example, UTC or America/New_York).");
        }

        return trimmed;
    }

    private static double ValidateDefaultDesiredRetention(double desiredRetention)
    {
        if (!double.IsFinite(desiredRetention) || desiredRetention is <= 0 or >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredRetention));
        }

        return desiredRetention;
    }
}

public sealed class InvalidReviewPreferencesException(
    string message = "Review preferences are outside the supported ranges.") : Exception(message);
