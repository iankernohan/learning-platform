namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewReminderDispatch
{
    public const string EmailChannel = "email";
    public const string PushChannel = "push";
    public const int MaxChannelLength = 32;

    private ReviewReminderDispatch()
    {
        UserId = string.Empty;
        Channel = EmailChannel;
    }

    public ReviewReminderDispatch(
        Guid id,
        string userId,
        DateOnly dispatchDate,
        int dueCount,
        int overdueCount,
        int topicCount,
        DateTimeOffset dispatchedAt,
        string channel = EmailChannel,
        DateTimeOffset? latestDueAtNotified = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Dispatch ID cannot be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);

        var normalizedChannel = channel.Trim().ToLowerInvariant();
        if (normalizedChannel is not (EmailChannel or PushChannel))
        {
            throw new ArgumentException("Dispatch channel must be 'email' or 'push'.", nameof(channel));
        }

        UserId = userId;
        Id = id;
        DispatchDate = dispatchDate;
        DueCount = dueCount;
        OverdueCount = overdueCount;
        TopicCount = topicCount;
        DispatchedAt = dispatchedAt.ToUniversalTime();
        Channel = normalizedChannel;
        LatestDueAtNotified = (latestDueAtNotified ?? dispatchedAt).ToUniversalTime();
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public DateOnly DispatchDate { get; private set; }

    public string Channel { get; private set; }

    public int DueCount { get; private set; }

    public int OverdueCount { get; private set; }

    public int TopicCount { get; private set; }

    public DateTimeOffset DispatchedAt { get; private set; }

    public DateTimeOffset LatestDueAtNotified { get; private set; }
}
