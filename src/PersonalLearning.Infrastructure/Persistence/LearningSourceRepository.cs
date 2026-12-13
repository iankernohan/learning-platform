using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningSourceRepository(LearningDbContext dbContext) : ILearningSourceRepository
{
    public async Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken)
    {
        await dbContext.LearningSources.AddAsync(learningSource, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.Entry(learningSource).State = EntityState.Detached;
    }

    public Task<LearningSource?> FindByIdAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        return dbContext.LearningSources
            .AsNoTracking()
            .SingleOrDefaultAsync(
                source => source.Id == sourceId && source.UserId == userId,
                cancellationToken);
    }

    public async Task<LearningSource?> TryStartProcessingAsync(
        Guid sourceId,
        string userId,
        Guid attemptId,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var updatedCount = await dbContext.LearningSources
            .Where(source =>
                source.Id == sourceId &&
                source.UserId == userId &&
                source.ProcessingStatus != KnowledgeProcessingStatus.Completed &&
                (source.ProcessingStatus != KnowledgeProcessingStatus.Processing ||
                 source.ProcessingLeaseExpiresAt == null ||
                 source.ProcessingLeaseExpiresAt <= now))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(source => source.ProcessingStatus, KnowledgeProcessingStatus.Processing)
                    .SetProperty(source => source.ProcessingAttemptCount, source => source.ProcessingAttemptCount + 1)
                    .SetProperty(source => source.LastProcessingAttemptAt, now)
                    .SetProperty(source => source.ProcessingAttemptId, attemptId)
                    .SetProperty(source => source.ProcessingLeaseExpiresAt, now + leaseDuration)
                    .SetProperty(source => source.ProcessingErrorCode, (string?)null),
                cancellationToken);
        if (updatedCount == 0)
        {
            return null;
        }

        return await dbContext.LearningSources
            .AsNoTracking()
            .SingleAsync(
                source => source.Id == sourceId && source.UserId == userId,
                cancellationToken);
    }

    public async Task FailProcessingAsync(
        Guid sourceId,
        string userId,
        Guid attemptId,
        string errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await dbContext.LearningSources
            .Where(source =>
                source.Id == sourceId &&
                source.UserId == userId &&
                source.ProcessingStatus == KnowledgeProcessingStatus.Processing &&
                source.ProcessingAttemptId == attemptId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(source => source.ProcessingStatus, KnowledgeProcessingStatus.Failed)
                    .SetProperty(source => source.LastProcessingAttemptAt, now)
                    .SetProperty(source => source.ProcessingAttemptId, (Guid?)null)
                    .SetProperty(source => source.ProcessingLeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(source => source.ProcessingErrorCode, errorCode),
                cancellationToken);
    }

    public async Task<LearningSourcePage> ListByUserAsync(
        string userId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var userSources = dbContext.LearningSources
            .AsNoTracking()
            .Where(source => source.UserId == userId);

        var totalCount = await userSources.LongCountAsync(cancellationToken);
        var items = await userSources
            .OrderByDescending(source => source.CreatedAt)
            .ThenByDescending(source => source.Id)
            .Skip(offset)
            .Take(limit)
            .ToArrayAsync(cancellationToken);

        return new LearningSourcePage(items, offset, limit, totalCount);
    }

    public async Task<bool> DeleteByIdAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var sourceExists = await dbContext.LearningSources
            .AsNoTracking()
            .AnyAsync(source => source.Id == sourceId && source.UserId == userId, cancellationToken);
        if (!sourceExists)
        {
            return false;
        }

        var retrievalItemIds = await dbContext.RetrievalItems
            .Where(item => item.SourceId == sourceId && item.UserId == userId)
            .Select(item => item.Id)
            .ToArrayAsync(cancellationToken);

        if (retrievalItemIds.Length > 0)
        {
            var affectedSessionItems = await dbContext.ReviewSessionItems
                .AsNoTracking()
                .Where(item => item.UserId == userId && retrievalItemIds.Contains(item.RetrievalItemId))
                .Select(item => new { item.Id, item.SessionId })
                .ToArrayAsync(cancellationToken);

            if (affectedSessionItems.Length > 0)
            {
                var affectedSessionItemIds = affectedSessionItems
                    .Select(item => item.Id)
                    .ToArray();
                var affectedSessionIds = affectedSessionItems
                    .Select(item => item.SessionId)
                    .Distinct()
                    .ToArray();

                await dbContext.ReviewLogs
                    .Where(log => log.UserId == userId && affectedSessionItemIds.Contains(log.ReviewSessionItemId))
                    .ExecuteDeleteAsync(cancellationToken);

                await dbContext.ReviewSessionItems
                    .Where(item => item.UserId == userId && affectedSessionItemIds.Contains(item.Id))
                    .ExecuteDeleteAsync(cancellationToken);

                var affectedSessions = await dbContext.ReviewSessions
                    .Include(session => session.Items)
                    .Where(session => session.UserId == userId && affectedSessionIds.Contains(session.Id))
                    .ToListAsync(cancellationToken);

                var now = DateTimeOffset.UtcNow;
                foreach (var session in affectedSessions)
                {
                    if (session.Items.Count == 0)
                    {
                        dbContext.ReviewSessions.Remove(session);
                        continue;
                    }

                    var orderedRemaining = session.Items
                        .OrderBy(item => item.Order)
                        .ToList();
                    for (var index = 0; index < orderedRemaining.Count; index++)
                    {
                        var remainingItem = orderedRemaining[index];
                        if (remainingItem.Order != index)
                        {
                            await dbContext.ReviewSessionItems
                                .Where(item => item.Id == remainingItem.Id && item.UserId == userId)
                                .ExecuteUpdateAsync(
                                    setters => setters.SetProperty(item => item.Order, index),
                                    cancellationToken);
                            remainingItem.UpdateOrder(index);
                        }
                    }

                    session.ReconcileRemainingItems(now);
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                foreach (var session in affectedSessions)
                {
                    dbContext.Entry(session).State = EntityState.Detached;
                }
            }

            await dbContext.RetrievalItems
                .Where(item => item.SourceId == sourceId && item.UserId == userId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await dbContext.KnowledgeReviewEvents
            .Where(reviewEvent => reviewEvent.SourceId == sourceId && reviewEvent.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        await dbContext.KnowledgeRelationships
            .Where(relationship => relationship.SourceId == sourceId && relationship.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        await dbContext.KnowledgeConcepts
            .Where(concept => concept.SourceId == sourceId && concept.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        var deletedSources = await dbContext.LearningSources
            .Where(source => source.Id == sourceId && source.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return deletedSources > 0;
    }
}
