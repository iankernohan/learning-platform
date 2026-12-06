namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewReminderDispatch
{
    private ReviewReminderDispatch()
    {
        UserId = string.Empty;
    }

    public ReviewReminderDispatch(
        Guid id,
        string userId,
        DateOnly dispatchDate,
        int dueCount,
        int overdueCount,
        int topicCount,
        DateTimeOffset dispatchedAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Dispatch ID cannot be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        UserId = userId;
        Id = id;
        DispatchDate = dispatchDate;
        DueCount = dueCount;
        OverdueCount = overdueCount;
        TopicCount = topicCount;
        DispatchedAt = dispatchedAt;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public DateOnly DispatchDate { get; private set; }

    public int DueCount { get; private set; }

    public int OverdueCount { get; private set; }

    public int TopicCount { get; private set; }

    public DateTimeOffset DispatchedAt { get; private set; }
}
