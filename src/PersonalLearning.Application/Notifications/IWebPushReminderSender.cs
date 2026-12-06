using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Application.Notifications;

public enum WebPushDeliveryStatus
{
    Sent = 0,
    SubscriptionGone = 1,
    Failed = 2,
    Unavailable = 3
}

public sealed record WebPushDeliveryResult(
    WebPushDeliveryStatus Status,
    int? HttpStatusCode = null,
    string? ErrorMessage = null);

public interface IWebPushReminderSender
{
    bool IsConfigured => true;

    Task<WebPushDeliveryResult> SendAsync(
        PushSubscriptionRecord subscription,
        WebPushReminderPayload payload,
        CancellationToken cancellationToken);
}

public sealed class UnavailableWebPushReminderSender : IWebPushReminderSender
{
    public bool IsConfigured => false;

    public Task<WebPushDeliveryResult> SendAsync(
        PushSubscriptionRecord subscription,
        WebPushReminderPayload payload,
        CancellationToken cancellationToken) =>
        Task.FromResult(new WebPushDeliveryResult(
            WebPushDeliveryStatus.Unavailable,
            ErrorMessage: "Web Push reminder delivery is not configured."));
}
