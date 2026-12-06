namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewPreferencesRecord
{
    private ReviewPreferencesRecord()
    {
        UserId = string.Empty;
    }

    public ReviewPreferencesRecord(
        string userId,
        int targetDurationMinutes = DefaultTargetDurationMinutes,
        int maximumDueItemsPerSession = DefaultMaximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay = DefaultMaximumNewItemsPerUtcDay,
        double desiredRetention = DefaultDesiredRetention,
        bool emailRemindersEnabled = false,
        string? reminderEmail = null,
        string reminderTimeZone = DefaultReminderTimeZone,
        int reminderHourLocal = DefaultReminderHourLocal,
        bool pushRemindersEnabled = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        UserId = userId;
        TargetDurationMinutes = targetDurationMinutes;
        MaximumDueItemsPerSession = maximumDueItemsPerSession;
        MaximumNewItemsPerUtcDay = maximumNewItemsPerUtcDay;
        DesiredRetention = desiredRetention;
        EmailRemindersEnabled = emailRemindersEnabled;
        ReminderEmail = reminderEmail;
        ReminderTimeZone = reminderTimeZone;
        ReminderHourLocal = reminderHourLocal;
        PushRemindersEnabled = pushRemindersEnabled;
    }

    public const int DefaultTargetDurationMinutes = 10;
    public const int DefaultMaximumDueItemsPerSession = 20;
    public const int DefaultMaximumNewItemsPerUtcDay = 5;
    public const double DefaultDesiredRetention = 0.9;
    public const string DefaultReminderTimeZone = "UTC";
    public const int DefaultReminderHourLocal = 9;

    public string UserId { get; private set; }

    public int TargetDurationMinutes { get; private set; }

    public int MaximumDueItemsPerSession { get; private set; }

    public int MaximumNewItemsPerUtcDay { get; private set; }

    public double DesiredRetention { get; private set; }

    public bool EmailRemindersEnabled { get; private set; }

    public string? ReminderEmail { get; private set; }

    public string ReminderTimeZone { get; private set; }

    public int ReminderHourLocal { get; private set; }

    public bool PushRemindersEnabled { get; private set; }
}
