using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Application.Notifications;

public interface IPushSubscriptionRepository
{
    Task<IReadOnlyList<PushSubscriptionRecord>> ListByUserAsync(string userId, CancellationToken cancellationToken);

    Task<PushSubscriptionRecord?> FindByEndpointAsync(string userId, string endpoint, CancellationToken cancellationToken);

    Task<int> CountByUserAsync(string userId, CancellationToken cancellationToken);

    Task AddAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken);

    Task UpdateAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken);

    Task MarkUsedAsync(string userId, Guid id, DateTimeOffset usedAt, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken cancellationToken);
}
