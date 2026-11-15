using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class KnowledgeRepository(LearningDbContext dbContext) : IKnowledgeRepository
{
    public async Task<KnowledgeGraph> GetBySourceAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        var concepts = await dbContext.KnowledgeConcepts
            .AsNoTracking()
            .Where(concept => concept.SourceId == sourceId && concept.UserId == userId)
            .OrderBy(concept => concept.CreatedAt)
            .ThenBy(concept => concept.Id)
            .ToArrayAsync(cancellationToken);
        var relationships = await dbContext.KnowledgeRelationships
            .AsNoTracking()
            .Where(relationship => relationship.SourceId == sourceId && relationship.UserId == userId)
            .OrderBy(relationship => relationship.CreatedAt)
            .ThenBy(relationship => relationship.Id)
            .ToArrayAsync(cancellationToken);
        var reviewHistory = await dbContext.KnowledgeReviewEvents
            .AsNoTracking()
            .Where(reviewEvent => reviewEvent.SourceId == sourceId && reviewEvent.UserId == userId)
            .OrderBy(reviewEvent => reviewEvent.CreatedAt)
            .ThenBy(reviewEvent => reviewEvent.Id)
            .ToArrayAsync(cancellationToken);

        return new KnowledgeGraph(concepts, relationships, reviewHistory);
    }

    public Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(
        Guid conceptId,
        string userId,
        CancellationToken cancellationToken)
    {
        return dbContext.KnowledgeConcepts.SingleOrDefaultAsync(
            concept => concept.Id == conceptId && concept.UserId == userId,
            cancellationToken);
    }

    public Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(
        Guid relationshipId,
        string userId,
        CancellationToken cancellationToken)
    {
        return dbContext.KnowledgeRelationships.SingleOrDefaultAsync(
            relationship => relationship.Id == relationshipId && relationship.UserId == userId,
            cancellationToken);
    }

    public async Task SaveExtractionAsync(
        LearningSource source,
        IReadOnlyList<KnowledgeConcept> concepts,
        IReadOnlyList<KnowledgeRelationship> relationships,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var sourceEntry = dbContext.Entry(source);
            sourceEntry.Property(value => value.ProcessingStatus).IsModified = true;
            sourceEntry.Property(value => value.ProcessingAttemptCount).IsModified = true;
            sourceEntry.Property(value => value.LastProcessingAttemptAt).IsModified = true;
            sourceEntry.Property(value => value.ProcessingErrorCode).IsModified = true;
            await dbContext.KnowledgeConcepts.AddRangeAsync(concepts, cancellationToken);
            await dbContext.KnowledgeRelationships.AddRangeAsync(relationships, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task SaveConceptReviewAsync(
        KnowledgeConcept concept,
        KnowledgeReviewEvent reviewEvent,
        CancellationToken cancellationToken)
    {
        dbContext.KnowledgeConcepts.Update(concept);
        await dbContext.KnowledgeReviewEvents.AddAsync(reviewEvent, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveRelationshipReviewAsync(
        KnowledgeRelationship relationship,
        KnowledgeReviewEvent reviewEvent,
        CancellationToken cancellationToken)
    {
        dbContext.KnowledgeRelationships.Update(relationship);
        await dbContext.KnowledgeReviewEvents.AddAsync(reviewEvent, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
