using PersonalLearning.Application.Identity;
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
    IRetrievalItemGenerator generator,
    RetrievalItemGenerationValidator validator)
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
        if (acceptedConcepts.Length == 0)
        {
            throw new NoApprovedRetrievalConceptsException();
        }

        var fingerprint = RetrievalItemKnowledgeFingerprint.Create(sourceId, currentUser.Subject, acceptedConcepts);
        var existing = await retrievalItemRepository.FindGenerationAsync(
            sourceId,
            currentUser.Subject,
            fingerprint,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var approvedConcepts = acceptedConcepts
            .Select(concept => new ApprovedRetrievalConcept(
                concept.Id,
                concept.Name,
                concept.Definition,
                concept.Explanation,
                concept.Evidence))
            .ToArray();
        var contract = await generator.GenerateAsync(
            new RetrievalItemGenerationRequest(source.Id, source.OriginalContent, approvedConcepts),
            cancellationToken);
        validator.Validate(contract, source.OriginalContent, approvedConcepts);

        var now = DateTimeOffset.UtcNow;
        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var items = contract.Items
            .Select((item, index) =>
            {
                var type = Enum.Parse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false);
                var selectedConcepts = item.ConceptIds.Select(conceptId => conceptsById[conceptId]).ToArray();
                return new RetrievalItem(
                    currentUser.Subject,
                    source.Id,
                    RetrievalItemGenerationValidator.CreatePrompt(type, selectedConcepts),
                    type,
                    RetrievalItemGenerationValidator.CreateReferenceAnswer(selectedConcepts),
                    RetrievalItemGenerationValidator.CreateEvaluationRubric(type),
                    fingerprint,
                    index,
                    selectedConcepts
                        .Select(concept => new RetrievalItemConcept(concept.Id, concept.Evidence))
                        .ToArray(),
                    now);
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
