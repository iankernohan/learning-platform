using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class PushSubscriptionRepository(LearningDbContext dbContext) : IPushSubscriptionRepository
{
    public async Task<IReadOnlyList<PushSubscriptionRecord>> ListByUserAsync(
        string userId,
        CancellationToken cancellationToken) =>
        await dbContext.PushSubscriptions
            .AsNoTracking()
            .Where(subscription => subscription.UserId == userId)
            .OrderByDescending(subscription => subscription.CreatedAt)
            .ThenBy(subscription => subscription.Id)
            .ToArrayAsync(cancellationToken);

    public Task<PushSubscriptionRecord?> FindByEndpointAsync(
        string userId,
        string endpoint,
        CancellationToken cancellationToken) =>
        dbContext.PushSubscriptions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                subscription => subscription.UserId == userId && subscription.Endpoint == endpoint,
                cancellationToken);

    public Task<int> CountByUserAsync(string userId, CancellationToken cancellationToken) =>
        dbContext.PushSubscriptions
            .AsNoTracking()
            .CountAsync(subscription => subscription.UserId == userId, cancellationToken);

    public async Task AddAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken)
    {
        dbContext.PushSubscriptions.Add(subscription);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken)
    {
        await dbContext.PushSubscriptions
            .Where(existing => existing.Id == subscription.Id && existing.UserId == subscription.UserId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(existing => existing.P256dh, subscription.P256dh)
                    .SetProperty(existing => existing.Auth, subscription.Auth)
                    .SetProperty(existing => existing.DeviceLabel, subscription.DeviceLabel)
                    .SetProperty(existing => existing.UpdatedAt, subscription.UpdatedAt),
                cancellationToken);
    }

    public async Task MarkUsedAsync(
        string userId,
        Guid id,
        DateTimeOffset usedAt,
        CancellationToken cancellationToken)
    {
        await dbContext.PushSubscriptions
            .Where(existing => existing.Id == id && existing.UserId == userId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(existing => existing.LastUsedAt, usedAt),
                cancellationToken);
    }

    public async Task<bool> DeleteAsync(string userId, Guid id, CancellationToken cancellationToken)
    {
        var deleted = await dbContext.PushSubscriptions
            .Where(subscription => subscription.Id == id && subscription.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted > 0;
    }
}
