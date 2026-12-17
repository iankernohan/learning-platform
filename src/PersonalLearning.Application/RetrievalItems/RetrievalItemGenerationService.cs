using PersonalLearning.Application.Identity;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class RetrievalItemGenerationService(
    ICurrentUser currentUser,
    ILearningSourceRepository sourceRepository,
    IKnowledgeRepository knowledgeRepository,
    IRetrievalItemRepository retrievalItemRepository,
    IProviderConsentGate providerConsent,
    IRetrievalItemGenerator generator,
    PedagogicalRetrievalItemGenerationValidator validator,
    RetrievalItemGenerationNormalizer? normalizer = null)
{
    public async Task<IReadOnlyList<RetrievalItem>?> GenerateAsync(
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        var source = await sourceRepository.FindByIdAndUserAsync(
            sourceId,
            currentUser.Subject,
            cancellationToken);
        if (source is null)
        {
            return null;
        }

        var knowledge = await knowledgeRepository.GetBySourceAndUserAsync(
            sourceId,
            currentUser.Subject,
            cancellationToken);
        var acceptedConcepts = knowledge.Concepts
            .Where(concept =>
                concept.UserId == currentUser.Subject &&
                concept.SourceId == sourceId &&
                concept.ReviewStatus == KnowledgeReviewStatus.Accepted)
            .OrderBy(concept => concept.Id)
            .ToArray();
        var acceptedConceptIds = acceptedConcepts.Select(concept => concept.Id).ToHashSet();
        var acceptedRelationships = knowledge.Relationships
            .Where(relationship =>
                relationship.UserId == currentUser.Subject &&
                relationship.SourceId == sourceId &&
                relationship.ReviewStatus == KnowledgeReviewStatus.Accepted &&
                acceptedConceptIds.Contains(relationship.FromConceptId) &&
                acceptedConceptIds.Contains(relationship.ToConceptId))
            .OrderBy(relationship => relationship.Id)
            .ToArray();
        if (acceptedConcepts.Length == 0)
        {
            throw new NoApprovedRetrievalConceptsException();
        }

        var fingerprint = RetrievalItemKnowledgeFingerprint.Create(
            sourceId,
            currentUser.Subject,
            acceptedConcepts,
            acceptedRelationships);
        var existing = await retrievalItemRepository.FindGenerationAsync(
            sourceId,
            currentUser.Subject,
            fingerprint,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        await providerConsent.EnsureGrantedAsync(cancellationToken);

        var approvedConcepts = acceptedConcepts
            .Select(concept => new ApprovedRetrievalConcept(
                concept.Id,
                concept.Name,
                concept.Definition,
                concept.Explanation,
                concept.Evidence,
                concept.ApplicationEvidence))
            .ToArray();
        var approvedConnections = acceptedRelationships
            .Select(relationship => new ApprovedRetrievalConnection(
                relationship.Id,
                relationship.FromConceptId,
                relationship.ToConceptId,
                relationship.Type,
                relationship.Evidence))
            .ToArray();
        validator.ValidateKnowledge(source.OriginalContent, approvedConcepts, approvedConnections);
        var rawContract = await generator.GenerateAsync(
            new RetrievalItemGenerationRequest(
                source.Id,
                source.OriginalContent,
                approvedConcepts,
                approvedConnections),
            cancellationToken);
        var activeNormalizer = normalizer ?? new RetrievalItemGenerationNormalizer();
        var contract = activeNormalizer.Normalize(
            rawContract,
            source.OriginalContent,
            approvedConcepts,
            approvedConnections);
        validator.Validate(contract, source.OriginalContent, approvedConcepts, approvedConnections);

        var now = DateTimeOffset.UtcNow;
        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var items = contract.Items
            .Select((item, index) =>
            {
                var type = Enum.Parse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false);
                var selectedConcepts = item.ConceptIds.Select(conceptId => conceptsById[conceptId]).ToArray();
                var selectedConnection = item.RelationshipId is Guid relationshipId
                    ? approvedConnections.Single(connection => connection.Id == relationshipId)
                    : null;
                return new RetrievalItem(
                    currentUser.Subject,
                    source.Id,
                    item.Prompt ?? RetrievalItemGenerationValidator.CreatePrompt(type, selectedConcepts, selectedConnection),
                    type,
                    item.ReferenceAnswer ?? RetrievalItemGenerationValidator.CreateReferenceAnswer(type, selectedConcepts, selectedConnection),
                    item.EvaluationRubric ?? RetrievalItemGenerationValidator.CreateEvaluationRubric(type, selectedConcepts),
                    fingerprint,
                    index,
                    selectedConcepts
                        .Select(concept => new RetrievalItemConcept(concept.Id, concept.Evidence))
                        .ToArray(),
                    now,
                    selectedConnection?.Id,
                    selectedConnection?.Evidence);
            })
            .ToArray();

        return await retrievalItemRepository.SaveGenerationAsync(
            source.Id,
            currentUser.Subject,
            fingerprint,
            items,
            cancellationToken);
    }

    public async Task<IReadOnlyList<RetrievalItem>?> GetBySourceAsync(
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        var source = await sourceRepository.FindByIdAndUserAsync(
            sourceId,
            currentUser.Subject,
            cancellationToken);
        return source is null
            ? null
            : await retrievalItemRepository.GetBySourceAndUserAsync(
                sourceId,
                currentUser.Subject,
                cancellationToken);
    }

    public Task<RetrievalItem?> GetByIdAsync(Guid itemId, CancellationToken cancellationToken) =>
        retrievalItemRepository.FindByIdAndUserAsync(itemId, currentUser.Subject, cancellationToken);
}

public sealed class NoApprovedRetrievalConceptsException : Exception
{
    public NoApprovedRetrievalConceptsException()
        : base("The source has no approved concepts available for retrieval generation.")
    {
    }
}

public sealed class RetrievalItemKnowledgeChangedException : Exception
{
    public RetrievalItemKnowledgeChangedException()
        : base("The approved concepts changed during retrieval generation.")
    {
    }
}
