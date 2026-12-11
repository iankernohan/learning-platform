using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemSchedulingStateRepository(LearningDbContext dbContext) : ISchedulingStateRepository
{
    public async Task<SchedulingState?> ReviewAndUpdateAsync(
        Guid retrievalItemId,
        string userId,
        Func<SchedulingState, SchedulingState> review,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var current = await dbContext.RetrievalItemSchedulingStates
            .FromSqlInterpolated($"""
                SELECT state.*
                FROM retrieval_item_scheduling_states AS state
                WHERE state."RetrievalItemId" = {retrievalItemId}
                  AND EXISTS (
                      SELECT 1
                      FROM retrieval_items AS item
                      WHERE item."Id" = state."RetrievalItemId"
                        AND item."UserId" = {userId})
                FOR UPDATE OF state
                """)
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        current.SetState(review(current.ToSchedulingState()));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return current.ToSchedulingState();
    }

    public async Task<IReadOnlyDictionary<Guid, SchedulingState>> GetByRetrievalItemIdsAsync(
        IReadOnlyCollection<Guid> retrievalItemIds,
        string userId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (retrievalItemIds.Count == 0)
        {
            return new Dictionary<Guid, SchedulingState>();
        }

        var distinctIds = retrievalItemIds.Distinct().ToArray();
        var rows = await (
            from state in dbContext.RetrievalItemSchedulingStates.AsNoTracking()
            join item in dbContext.RetrievalItems.AsNoTracking()
                on state.RetrievalItemId equals item.Id
            where item.UserId == userId && distinctIds.Contains(state.RetrievalItemId)
            select state)
            .ToArrayAsync(cancellationToken);

        return rows.ToDictionary(row => row.RetrievalItemId, row => row.ToSchedulingState());
    }
}
