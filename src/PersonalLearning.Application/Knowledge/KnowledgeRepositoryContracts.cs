using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.Knowledge;

public sealed record KnowledgeGraph(
    IReadOnlyList<KnowledgeConcept> Concepts,
    IReadOnlyList<KnowledgeRelationship> Relationships,
    IReadOnlyList<KnowledgeReviewEvent> ReviewHistory);

public interface IKnowledgeRepository
{
    Task<KnowledgeGraph> GetBySourceAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken);

    Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(
        Guid conceptId,
        string userId,
        CancellationToken cancellationToken);

    Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(
        Guid relationshipId,
        string userId,
        CancellationToken cancellationToken);

    Task SaveExtractionAsync(
        Guid sourceId,
        string userId,
        Guid attemptId,
        IReadOnlyList<KnowledgeConcept> concepts,
        IReadOnlyList<KnowledgeRelationship> relationships,
        IReadOnlyList<KnowledgeReviewEvent> reviewHistory,
        string? subject,
        string? topic,
        string[]? tags,
        CancellationToken cancellationToken);

    Task SaveConceptReviewAsync(
        KnowledgeConcept concept,
        KnowledgeReviewEvent reviewEvent,
        CancellationToken cancellationToken);

    Task SaveRelationshipReviewAsync(
        KnowledgeRelationship relationship,
        KnowledgeReviewEvent reviewEvent,
        CancellationToken cancellationToken);
}
