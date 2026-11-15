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
    }

    public Task<LearningSource?> FindByIdAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        return dbContext.LearningSources.SingleOrDefaultAsync(
            source => source.Id == sourceId && source.UserId == userId,
            cancellationToken);
    }

    public async Task<LearningSource?> TryStartProcessingAsync(
        Guid sourceId,
        string userId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var updatedCount = await dbContext.LearningSources
            .Where(source =>
                source.Id == sourceId &&
                source.UserId == userId &&
                source.ProcessingStatus != KnowledgeProcessingStatus.Completed &&
                source.ProcessingStatus != KnowledgeProcessingStatus.Processing)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(source => source.ProcessingStatus, KnowledgeProcessingStatus.Processing)
                    .SetProperty(source => source.ProcessingAttemptCount, source => source.ProcessingAttemptCount + 1)
                    .SetProperty(source => source.LastProcessingAttemptAt, now)
                    .SetProperty(source => source.ProcessingErrorCode, (string?)null),
                cancellationToken);
        if (updatedCount == 0)
        {
            return null;
        }

        var source = await dbContext.LearningSources.SingleAsync(
            source => source.Id == sourceId && source.UserId == userId,
            cancellationToken);
        await dbContext.Entry(source).ReloadAsync(cancellationToken);
        return source;
    }

    public Task SaveAsync(LearningSource learningSource, CancellationToken cancellationToken)
    {
        var entry = dbContext.Entry(learningSource);
        if (entry.State == EntityState.Detached)
        {
            dbContext.LearningSources.Attach(learningSource);
        }

        MarkProcessingPropertiesModified(learningSource);
        return dbContext.SaveChangesAsync(cancellationToken);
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

    private void MarkProcessingPropertiesModified(LearningSource source)
    {
        var entry = dbContext.Entry(source);
        entry.Property(value => value.ProcessingStatus).IsModified = true;
        entry.Property(value => value.ProcessingAttemptCount).IsModified = true;
        entry.Property(value => value.LastProcessingAttemptAt).IsModified = true;
        entry.Property(value => value.ProcessingErrorCode).IsModified = true;
    }
}
