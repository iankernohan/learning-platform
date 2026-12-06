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

}
