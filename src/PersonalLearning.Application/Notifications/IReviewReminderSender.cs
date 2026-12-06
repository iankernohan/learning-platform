namespace PersonalLearning.Application.Notifications;

public sealed record ReviewReminderDigestTopic(
    string ConceptName,
    string? Subject,
    string? Topic,
    int DueCount,
    int OverdueCount);

public sealed record ReviewReminderMessage(
    string RecipientEmail,
    int TotalDueCount,
    int OverdueCount,
    IReadOnlyList<ReviewReminderDigestTopic> TopTopics,
    Uri ReviewUrl);

public interface IReviewReminderSender
{
    bool IsConfigured => true;

    Task SendAsync(ReviewReminderMessage message, CancellationToken cancellationToken);
}

public sealed class ReviewReminderDeliveryUnavailableException(
    string message = "Review reminder email delivery is not configured.") : Exception(message);

public sealed class UnavailableReviewReminderSender : IReviewReminderSender
{
    public bool IsConfigured => false;

    public Task SendAsync(ReviewReminderMessage message, CancellationToken cancellationToken) =>
        throw new ReviewReminderDeliveryUnavailableException();
}
