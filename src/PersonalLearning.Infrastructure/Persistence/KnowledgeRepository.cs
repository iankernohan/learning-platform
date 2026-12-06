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
        Guid sourceId,
        string userId,
        Guid attemptId,
        IReadOnlyList<KnowledgeConcept> concepts,
        IReadOnlyList<KnowledgeRelationship> relationships,
        IReadOnlyList<KnowledgeReviewEvent> reviewHistory,
        string? subject,
        string? topic,
        string[]? tags,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var completedAt = DateTimeOffset.UtcNow;
            var updatedCount = await dbContext.LearningSources
                .Where(source =>
                    source.Id == sourceId &&
                    source.UserId == userId &&
                    source.ProcessingStatus == KnowledgeProcessingStatus.Processing &&
                    source.ProcessingAttemptId == attemptId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(source => source.ProcessingStatus, KnowledgeProcessingStatus.Completed)
                        .SetProperty(source => source.LastProcessingAttemptAt, completedAt)
                        .SetProperty(source => source.ProcessingAttemptId, (Guid?)null)
                        .SetProperty(source => source.ProcessingLeaseExpiresAt, (DateTimeOffset?)null)
                        .SetProperty(source => source.ProcessingErrorCode, (string?)null)
                        .SetProperty(source => source.Subject, subject)
                        .SetProperty(source => source.Topic, topic)
                        .SetProperty(source => source.Tags, tags),
                    cancellationToken);
            if (updatedCount == 0)
            {
                throw new KnowledgeProcessingLeaseLostException();
            }

            await dbContext.KnowledgeConcepts.AddRangeAsync(concepts, cancellationToken);
            await dbContext.KnowledgeRelationships.AddRangeAsync(relationships, cancellationToken);
            await dbContext.KnowledgeReviewEvents.AddRangeAsync(reviewHistory, cancellationToken);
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
