using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Application.Notifications;

public sealed class PushSubscriptionService(
    ICurrentUser currentUser,
    IPushSubscriptionRepository repository,
    WebPushOptions webPushOptions,
    TimeProvider timeProvider)
{
    public const int MaxSubscriptionsPerUser = 10;

    public PushSubscriptionClientConfig GetClientConfig() => webPushOptions.ToClientConfig();

    public async Task<IReadOnlyList<PushSubscriptionSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var subscriptions = await repository.ListByUserAsync(currentUser.Subject, cancellationToken);
        return subscriptions.Select(ToSummary).ToArray();
    }

    public async Task<PushSubscriptionSummary> UpsertAsync(
        string? endpoint,
        string? p256dh,
        string? auth,
        string? deviceLabel,
        CancellationToken cancellationToken)
    {
        string normalizedEndpoint;
        string normalizedP256dh;
        string normalizedAuth;
        string? normalizedDeviceLabel;
        try
        {
            normalizedEndpoint = PushSubscriptionRecord.ValidateAndNormalizeEndpoint(endpoint);
            normalizedP256dh = PushSubscriptionRecord.ValidateAndNormalizeBase64UrlKey(
                p256dh,
                nameof(p256dh),
                PushSubscriptionRecord.MaxP256dhLength);
            normalizedAuth = PushSubscriptionRecord.ValidateAndNormalizeBase64UrlKey(
                auth,
                nameof(auth),
                PushSubscriptionRecord.MaxAuthLength);
            normalizedDeviceLabel = PushSubscriptionRecord.NormalizeAndValidateDeviceLabel(deviceLabel);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidPushSubscriptionException(exception.Message, exception);
        }

        var userId = currentUser.Subject;
        var now = timeProvider.GetUtcNow();
        var existing = await repository.FindByEndpointAsync(userId, normalizedEndpoint, cancellationToken);
        if (existing is not null)
        {
            existing.UpdateKeys(normalizedP256dh, normalizedAuth, normalizedDeviceLabel, now);
            await repository.UpdateAsync(existing, cancellationToken);
            return ToSummary(existing);
        }

        var currentCount = await repository.CountByUserAsync(userId, cancellationToken);
        if (currentCount >= MaxSubscriptionsPerUser)
        {
            throw new PushSubscriptionLimitExceededException(
                $"A maximum of {MaxSubscriptionsPerUser} active push subscriptions per user is allowed.");
        }

        var created = new PushSubscriptionRecord(
            Guid.NewGuid(),
            userId,
            normalizedEndpoint,
            normalizedP256dh,
            normalizedAuth,
            normalizedDeviceLabel,
            now,
            now);

        await repository.AddAsync(created, cancellationToken);
        return ToSummary(created);
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            return Task.FromResult(false);
        }

        return repository.DeleteAsync(currentUser.Subject, id, cancellationToken);
    }

    private static PushSubscriptionSummary ToSummary(PushSubscriptionRecord record) =>
        new(
            record.Id,
            record.GetEndpointHost(),
            record.DeviceLabel,
            record.CreatedAt,
            record.LastUsedAt);
}

public sealed record PushSubscriptionSummary(
    Guid Id,
    string EndpointHost,
    string? DeviceLabel,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt);

public sealed class InvalidPushSubscriptionException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class PushSubscriptionLimitExceededException(string message)
    : Exception(message);
