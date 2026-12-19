using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.Knowledge;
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

    public async Task<LearningSourceSummaryPage> ListSummariesByUserAsync(
        string userId,
        int offset,
        int limit,
        LearningSourceListFilter? filter,
        CancellationToken cancellationToken)
    {
        var userSources = dbContext.LearningSources
            .AsNoTracking()
            .Where(source => source.UserId == userId);

        if (!string.IsNullOrWhiteSpace(filter?.Query))
        {
            var term = filter.Query.Trim().ToLowerInvariant();
            userSources = userSources.Where(source =>
                source.OriginalContent.ToLower().Contains(term) ||
                (source.Subject != null && source.Subject.ToLower().Contains(term)) ||
                (source.Topic != null && source.Topic.ToLower().Contains(term)) ||
                (source.Source != null && source.Source.ToLower().Contains(term)) ||
                (source.Tags != null && source.Tags.Any(tag => tag.ToLower().Contains(term))));
        }

        if (filter is not null)
        {
            userSources = filter.Status switch
            {
                LearningSourceStatusFilter.NeedsReview => userSources.Where(source =>
                    dbContext.KnowledgeConcepts.Any(c =>
                        c.UserId == userId &&
                        c.SourceId == source.Id &&
                        (c.ReviewStatus == KnowledgeReviewStatus.NeedsReview ||
                         c.ReviewStatus == KnowledgeReviewStatus.ClarificationRequested)) ||
                    dbContext.KnowledgeRelationships.Any(r =>
                        r.UserId == userId &&
                        r.SourceId == source.Id &&
                        (r.ReviewStatus == KnowledgeReviewStatus.NeedsReview ||
                         r.ReviewStatus == KnowledgeReviewStatus.ClarificationRequested))),
                LearningSourceStatusFilter.Unprocessed => userSources.Where(source =>
                    source.ProcessingStatus != KnowledgeProcessingStatus.Completed ||
                    !dbContext.KnowledgeConcepts.Any(c => c.UserId == userId && c.SourceId == source.Id)),
                LearningSourceStatusFilter.Ready => userSources.Where(source =>
                    dbContext.KnowledgeConcepts.Any(c => c.UserId == userId && c.SourceId == source.Id) &&
                    !dbContext.KnowledgeConcepts.Any(c =>
                        c.UserId == userId &&
                        c.SourceId == source.Id &&
                        (c.ReviewStatus == KnowledgeReviewStatus.NeedsReview ||
                         c.ReviewStatus == KnowledgeReviewStatus.ClarificationRequested)) &&
                    !dbContext.KnowledgeRelationships.Any(r =>
                        r.UserId == userId &&
                        r.SourceId == source.Id &&
                        (r.ReviewStatus == KnowledgeReviewStatus.NeedsReview ||
                         r.ReviewStatus == KnowledgeReviewStatus.ClarificationRequested))),
                _ => userSources,
            };
        }

        var totalCount = await userSources.LongCountAsync(cancellationToken);
        var sources = await userSources
            .OrderByDescending(source => source.CreatedAt)
            .ThenByDescending(source => source.Id)
            .Skip(offset)
            .Take(limit)
            .ToArrayAsync(cancellationToken);

        if (sources.Length == 0)
        {
            return new LearningSourceSummaryPage([], offset, limit, totalCount);
        }

        var sourceIds = sources.Select(source => source.Id).ToArray();

        var conceptCounts = await dbContext.KnowledgeConcepts
            .AsNoTracking()
            .Where(c => c.UserId == userId && sourceIds.Contains(c.SourceId))
            .GroupBy(c => c.SourceId)
            .Select(group => new
            {
                SourceId = group.Key,
                Total = group.Count(),
                NeedsReview = group.Count(c =>
                    c.ReviewStatus == KnowledgeReviewStatus.NeedsReview ||
                    c.ReviewStatus == KnowledgeReviewStatus.ClarificationRequested),
            })
            .ToDictionaryAsync(row => row.SourceId, cancellationToken);

        var relationshipNeedsReviewCounts = await dbContext.KnowledgeRelationships
            .AsNoTracking()
            .Where(r =>
                r.UserId == userId &&
                sourceIds.Contains(r.SourceId) &&
                (r.ReviewStatus == KnowledgeReviewStatus.NeedsReview ||
                 r.ReviewStatus == KnowledgeReviewStatus.ClarificationRequested))
            .GroupBy(r => r.SourceId)
            .Select(group => new
            {
                SourceId = group.Key,
                NeedsReview = group.Count(),
            })
            .ToDictionaryAsync(row => row.SourceId, row => row.NeedsReview, cancellationToken);

        var retrievalSummaries = await (
            from item in dbContext.RetrievalItems.AsNoTracking()
            where item.UserId == userId && sourceIds.Contains(item.SourceId) && item.IsActive
            join schedule in dbContext.RetrievalItemSchedulingStates.AsNoTracking()
                on item.Id equals schedule.RetrievalItemId into scheduleJoin
            from schedule in scheduleJoin.DefaultIfEmpty()
            group schedule == null ? (DateTimeOffset?)null : schedule.Due by item.SourceId into grouped
            select new
            {
                SourceId = grouped.Key,
                ActiveCount = grouped.Count(),
                NextDueAt = grouped.Min(),
            })
            .ToDictionaryAsync(row => row.SourceId, cancellationToken);

        var reviewCounts = await (
            from log in dbContext.ReviewLogs.AsNoTracking()
            join sessionItem in dbContext.ReviewSessionItems.AsNoTracking()
                on new { log.UserId, Id = log.ReviewSessionItemId }
                equals new { sessionItem.UserId, sessionItem.Id }
            join retrievalItem in dbContext.RetrievalItems.AsNoTracking()
                on sessionItem.RetrievalItemId equals retrievalItem.Id
            where log.UserId == userId &&
                  retrievalItem.UserId == userId &&
                  sourceIds.Contains(retrievalItem.SourceId)
            group log by retrievalItem.SourceId into grouped
            select new
            {
                SourceId = grouped.Key,
                ReviewCount = grouped.Count(),
            })
            .ToDictionaryAsync(row => row.SourceId, row => row.ReviewCount, cancellationToken);

        var summaries = sources.Select(source =>
        {
            conceptCounts.TryGetValue(source.Id, out var conceptSummary);
            relationshipNeedsReviewCounts.TryGetValue(source.Id, out var relationshipNeedsReview);
            retrievalSummaries.TryGetValue(source.Id, out var retrievalSummary);
            reviewCounts.TryGetValue(source.Id, out var reviewCount);

            return new LearningSourceSummary(
                source,
                ConceptCount: conceptSummary?.Total ?? 0,
                NeedsReviewCount: (conceptSummary?.NeedsReview ?? 0) + relationshipNeedsReview,
                ActiveRetrievalItemCount: retrievalSummary?.ActiveCount ?? 0,
                ReviewCount: reviewCount,
                NextDueAt: retrievalSummary?.NextDueAt);
        }).ToArray();

        return new LearningSourceSummaryPage(summaries, offset, limit, totalCount);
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
