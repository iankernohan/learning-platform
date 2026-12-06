using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemRepository(
    LearningDbContext dbContext,
    ISchedulingEngine schedulingEngine) : IRetrievalItemRepository
{
    public async Task<IReadOnlyList<RetrievalItem>> GetBySourceAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        return await dbContext.RetrievalItems
            .AsNoTracking()
            .Include(item => item.ConceptLinks)
            .Where(item => item.SourceId == sourceId && item.UserId == userId)
            .OrderBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .ToArrayAsync(cancellationToken);
    }

    public Task<RetrievalItem?> FindByIdAndUserAsync(
        Guid itemId,
        string userId,
        CancellationToken cancellationToken)
    {
        return dbContext.RetrievalItems
            .AsNoTracking()
            .Include(item => item.ConceptLinks)
            .SingleOrDefaultAsync(item => item.Id == itemId && item.UserId == userId, cancellationToken);
    }

    public Task<RetrievalItemMutationResult> UpdateIfNotInUnfinishedSessionAsync(
        Guid itemId,
        string userId,
        string prompt,
        RetrievalExerciseType exerciseType,
        string referenceAnswer,
        string evaluationRubric,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        return MutateIfNotInUnfinishedSessionAsync(
            itemId,
            userId,
            item =>
            {
                if (!item.SupportsExerciseType(exerciseType))
                {
                    return RetrievalItemMutationResult.InvalidExerciseType;
                }

                item.Update(prompt, exerciseType, referenceAnswer, evaluationRubric, now);
                return RetrievalItemMutationResult.Updated;
            },
            cancellationToken);
    }

    public Task<RetrievalItemMutationResult> SetActiveIfNotInUnfinishedSessionAsync(
        Guid itemId,
        string userId,
        bool isActive,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        MutateIfNotInUnfinishedSessionAsync(
            itemId,
            userId,
            item =>
            {
                item.SetActive(isActive, now);
                return RetrievalItemMutationResult.Updated;
            },
            cancellationToken);

    private async Task<RetrievalItemMutationResult> MutateIfNotInUnfinishedSessionAsync(
        Guid itemId,
        string userId,
        Func<RetrievalItem, RetrievalItemMutationResult> mutate,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({userId}, 0))",
                cancellationToken);
            var item = await dbContext.RetrievalItems
                .Include(retrievalItem => retrievalItem.ConceptLinks)
                .SingleOrDefaultAsync(
                    retrievalItem => retrievalItem.Id == itemId && retrievalItem.UserId == userId,
                    cancellationToken);
            if (item is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return RetrievalItemMutationResult.NotFound;
            }

            var isInUnfinishedSession = await dbContext.ReviewSessions
                .AnyAsync(
                    session => session.UserId == userId &&
                               session.CompletedAt == null &&
                               session.Items.Any(sessionItem => sessionItem.RetrievalItemId == itemId),
                    cancellationToken);
            if (isInUnfinishedSession)
            {
                await transaction.CommitAsync(cancellationToken);
                return RetrievalItemMutationResult.UnfinishedSessionConflict;
            }

            var result = mutate(item);
            if (result != RetrievalItemMutationResult.Updated)
            {
                await transaction.CommitAsync(cancellationToken);
                return result;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<IReadOnlyList<RetrievalItem>?> FindGenerationAsync(
        Guid sourceId,
        string userId,
        string knowledgeFingerprint,
        CancellationToken cancellationToken)
    {
        var items = await dbContext.RetrievalItems
            .AsNoTracking()
            .Include(item => item.ConceptLinks)
            .Where(item =>
                item.SourceId == sourceId &&
                item.UserId == userId &&
                item.KnowledgeFingerprint == knowledgeFingerprint)
            .OrderBy(item => item.GenerationOrdinal)
            .ToArrayAsync(cancellationToken);
        return items.Length == 0 ? null : items;
    }

    public async Task<IReadOnlyList<RetrievalItem>?> SaveGenerationAsync(
        Guid sourceId,
        string userId,
        string knowledgeFingerprint,
        IReadOnlyList<RetrievalItem> items,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var source = await dbContext.LearningSources
                .FromSqlInterpolated($"""
                    SELECT * FROM learning_sources
                    WHERE "Id" = {sourceId} AND "UserId" = {userId}
                    FOR UPDATE
                    """)
                .AsNoTracking()
                .SingleOrDefaultAsync(cancellationToken);
            if (source is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }

            var existing = await dbContext.RetrievalItems
                .AsNoTracking()
                .Include(item => item.ConceptLinks)
                .Where(item =>
                    item.SourceId == sourceId &&
                    item.UserId == userId &&
                    item.KnowledgeFingerprint == knowledgeFingerprint)
                .OrderBy(item => item.GenerationOrdinal)
                .ToArrayAsync(cancellationToken);
            if (existing.Length > 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return existing;
            }

            var sourceConcepts = await dbContext.KnowledgeConcepts
                .FromSqlInterpolated($"""
                    SELECT * FROM knowledge_concepts
                    WHERE "SourceId" = {sourceId} AND "UserId" = {userId}
                    ORDER BY "Id"
                    FOR UPDATE
                    """)
                .AsNoTracking()
                .ToArrayAsync(cancellationToken);
            var acceptedConcepts = sourceConcepts
                .Where(concept => concept.ReviewStatus == KnowledgeReviewStatus.Accepted)
                .ToArray();
            var acceptedConceptIds = acceptedConcepts.Select(concept => concept.Id).ToHashSet();
            var sourceRelationships = await dbContext.KnowledgeRelationships
                .FromSqlInterpolated($"""
                    SELECT * FROM knowledge_relationships
                    WHERE "SourceId" = {sourceId} AND "UserId" = {userId}
                    ORDER BY "Id"
                    FOR UPDATE
                    """)
                .AsNoTracking()
                .ToArrayAsync(cancellationToken);
            var acceptedRelationships = sourceRelationships
                .Where(relationship => relationship.ReviewStatus == KnowledgeReviewStatus.Accepted)
                .ToArray();
            acceptedRelationships = acceptedRelationships
                .Where(relationship =>
                    acceptedConceptIds.Contains(relationship.FromConceptId) &&
                    acceptedConceptIds.Contains(relationship.ToConceptId))
                .ToArray();
            if (RetrievalItemKnowledgeFingerprint.Create(
                    sourceId,
                    userId,
                    acceptedConcepts,
                    acceptedRelationships) != knowledgeFingerprint ||
                items.Any(item =>
                    item.UserId != userId ||
                    item.SourceId != sourceId ||
                    item.KnowledgeFingerprint != knowledgeFingerprint ||
                    (item.RelationshipId is Guid relationshipId &&
                     !acceptedRelationships.Any(relationship =>
                         relationship.Id == relationshipId &&
                         relationship.Evidence == item.RelationshipEvidence &&
                         item.ConceptLinks.Select(link => link.ConceptId).ToHashSet().SetEquals(
                             [relationship.FromConceptId, relationship.ToConceptId]))) ||
                    item.ConceptLinks.Any(link =>
                        !acceptedConcepts.Any(concept =>
                            concept.Id == link.ConceptId &&
                            source.OriginalContent.Contains(link.Evidence, StringComparison.Ordinal) &&
                            (concept.Evidence.Contains(link.Evidence, StringComparison.Ordinal) ||
                             link.Evidence.Contains(concept.Evidence, StringComparison.Ordinal))))))
            {
                throw new RetrievalItemKnowledgeChangedException();
            }

            await dbContext.RetrievalItems.AddRangeAsync(items, cancellationToken);
            await dbContext.RetrievalItemSchedulingStates.AddRangeAsync(
                items.Select(item => RetrievalItemSchedulingStateRecord.From(
                    item.Id,
                    schedulingEngine.Initialize(item.Id, item.CreatedAt))),
                cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return items;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }
}
