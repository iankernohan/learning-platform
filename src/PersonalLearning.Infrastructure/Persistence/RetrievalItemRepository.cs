using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemRepository(LearningDbContext dbContext) : IRetrievalItemRepository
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

            var acceptedConcepts = await dbContext.KnowledgeConcepts
                .Where(concept =>
                    concept.SourceId == sourceId &&
                    concept.UserId == userId &&
                    concept.ReviewStatus == KnowledgeReviewStatus.Accepted)
                .OrderBy(concept => concept.Id)
                .ToArrayAsync(cancellationToken);
            var acceptedConceptIds = acceptedConcepts.Select(concept => concept.Id).ToHashSet();
            var acceptedRelationships = await dbContext.KnowledgeRelationships
                .Where(relationship =>
                    relationship.SourceId == sourceId &&
                    relationship.UserId == userId &&
                    relationship.ReviewStatus == KnowledgeReviewStatus.Accepted)
                .OrderBy(relationship => relationship.Id)
                .ToArrayAsync(cancellationToken);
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
