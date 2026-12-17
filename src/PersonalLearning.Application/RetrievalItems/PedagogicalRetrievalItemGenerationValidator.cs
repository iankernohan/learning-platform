using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class PedagogicalRetrievalItemGenerationValidator
{
    public void Validate(
        RetrievalItemGenerationContract? contract,
        string originalContent,
        IReadOnlyCollection<ApprovedRetrievalConcept> approvedConcepts,
        IReadOnlyCollection<ApprovedRetrievalConnection>? approvedConnections = null)
    {
        if (contract is null ||
            contract.Version != RetrievalItemGenerationVersions.Current ||
            contract.Items is null ||
            approvedConcepts is null)
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.InvalidContractEnvelope);
        }

        if (contract.Items.Count < 1)
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.EmptyItems);
        }

        if (contract.Items.Count > 50)
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.TooManyItems);
        }

        ValidateKnowledge(originalContent, approvedConcepts, approvedConnections);

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var connectionsById = (approvedConnections ?? []).ToDictionary(connection => connection.Id);
        var itemKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in contract.Items)
        {
            if (item is null)
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidContractEnvelope);
            }

            if (!Enum.TryParse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false, out var type) ||
                !Enum.IsDefined(type) ||
                Enum.GetName(type) != item.ExerciseType)
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidExerciseType);
            }

            if (item.ConceptIds is null ||
                item.ConceptIds.Count is < 1 or > 5 ||
                item.ConceptIds.Distinct().Count() != item.ConceptIds.Count ||
                item.ConceptIds.Any(conceptId => !conceptsById.ContainsKey(conceptId)))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidConceptSelection);
            }

            if (type == RetrievalExerciseType.Connection)
            {
                if (item.ConceptIds.Count != 2 ||
                    item.RelationshipId is not Guid relationshipId ||
                    !connectionsById.TryGetValue(relationshipId, out var selectedConnection) ||
                    !HasSameEndpoints(item.ConceptIds, selectedConnection))
                {
                    throw new RetrievalItemGenerationValidationException(
                        RetrievalItemGenerationValidationReason.InvalidConnectionSelection);
                }
            }
            else
            {
                if (item.ConceptIds.Count != 1)
                {
                    throw new RetrievalItemGenerationValidationException(
                        RetrievalItemGenerationValidationReason.InvalidConceptSelection);
                }

                if (item.RelationshipId is not null)
                {
                    throw new RetrievalItemGenerationValidationException(
                        RetrievalItemGenerationValidationReason.InvalidConnectionSelection);
                }
            }

            if (!itemKeys.Add(CreateItemKey(type, item.ConceptIds)))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.DuplicateItemKey);
            }

            var selectedConcepts = item.ConceptIds.Select(conceptId => conceptsById[conceptId]).ToArray();
            var selectedRelationship = item.RelationshipId is Guid id ? connectionsById[id] : null;
            if (TryGetInvalidGeneratedContentReason(item, type, originalContent, selectedConcepts, selectedRelationship) is { } failureReason)
            {
                throw new RetrievalItemGenerationValidationException(failureReason);
            }
        }
    }

    public void ValidateKnowledge(
        string originalContent,
        IReadOnlyCollection<ApprovedRetrievalConcept> approvedConcepts,
        IReadOnlyCollection<ApprovedRetrievalConnection>? approvedConnections = null)
    {
        if (string.IsNullOrEmpty(originalContent) ||
            approvedConcepts is null ||
            approvedConcepts.Count == 0)
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.InvalidKnowledgeInput);
        }

        var seenConceptIds = new HashSet<Guid>();
        foreach (var concept in approvedConcepts)
        {
            if (concept is null ||
                concept.Id == Guid.Empty ||
                !seenConceptIds.Add(concept.Id) ||
                !IsText(concept.Name, 200) ||
                !IsText(concept.Definition, 4_000) ||
                (concept.Explanation is not null && !IsText(concept.Explanation, 4_000)) ||
                !IsText(concept.Evidence, 1_000) ||
                (concept.ApplicationEvidence is not null &&
                 !IsText(concept.ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength)))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidKnowledgeInput);
            }

            if (!originalContent.Contains(concept.Evidence, StringComparison.Ordinal) ||
                (concept.ApplicationEvidence is not null &&
                 !originalContent.Contains(concept.ApplicationEvidence, StringComparison.Ordinal)))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.ConceptEvidenceNotFound);
            }
        }

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var seenConnectionIds = new HashSet<Guid>();
        foreach (var connection in approvedConnections ?? [])
        {
            if (connection is null ||
                connection.Id == Guid.Empty ||
                !seenConnectionIds.Add(connection.Id) ||
                connection.FromConceptId == connection.ToConceptId ||
                !conceptsById.ContainsKey(connection.FromConceptId) ||
                !conceptsById.ContainsKey(connection.ToConceptId) ||
                !Enum.IsDefined(connection.Type) ||
                !IsText(connection.Evidence, 1_000))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidKnowledgeInput);
            }

            if (!originalContent.Contains(connection.Evidence, StringComparison.Ordinal))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.ConnectionEvidenceNotFound);
            }
        }
    }

    private static RetrievalItemGenerationValidationReason? TryGetInvalidGeneratedContentReason(
        GeneratedRetrievalItem item,
        RetrievalExerciseType type,
        string originalContent,
        IReadOnlyList<ApprovedRetrievalConcept> concepts,
        ApprovedRetrievalConnection? connection)
    {
        if (type == RetrievalExerciseType.Connection && connection is null)
        {
            return RetrievalItemGenerationValidationReason.InvalidConnectionSelection;
        }

        var hasAnyAuthoredField =
            item.Prompt is not null ||
            item.ReferenceAnswer is not null ||
            item.EvaluationRubric is not null ||
            item.Evidence is not null;

        if (hasAnyAuthoredField)
        {
            if (!IsText(item.Prompt, RetrievalItem.MaximumPromptLength) ||
                !IsText(item.ReferenceAnswer, RetrievalItem.MaximumReferenceAnswerLength) ||
                !IsText(item.EvaluationRubric, RetrievalItem.MaximumEvaluationRubricLength) ||
                item.Evidence is not { Count: >= 1 and <= 5 })
            {
                return RetrievalItemGenerationValidationReason.InvalidAuthoredContent;
            }

            foreach (var ev in item.Evidence)
            {
                if (!IsText(ev, 1_000))
                {
                    return RetrievalItemGenerationValidationReason.InvalidAuthoredContent;
                }

                if (!originalContent.Contains(ev, StringComparison.Ordinal))
                {
                    return RetrievalItemGenerationValidationReason.ItemEvidenceNotFound;
                }
            }

            return null;
        }

        if (type == RetrievalExerciseType.Application &&
            (concepts.Count != 1 ||
             !IsText(concepts[0].ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength)))
        {
            return RetrievalItemGenerationValidationReason.MissingApplicationEvidence;
        }

        var prompt = RetrievalItemGenerationValidator.CreatePrompt(type, concepts, connection);
        var answer = RetrievalItemGenerationValidator.CreateReferenceAnswer(type, concepts, connection);
        var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(type, concepts);
        return IsText(prompt, RetrievalItem.MaximumPromptLength) &&
               IsText(answer, RetrievalItem.MaximumReferenceAnswerLength) &&
               IsText(rubric, RetrievalItem.MaximumEvaluationRubricLength)
            ? null
            : RetrievalItemGenerationValidationReason.InvalidAuthoredContent;
    }

    private static bool HasSameEndpoints(
        IReadOnlyList<Guid> conceptIds,
        ApprovedRetrievalConnection connection) =>
        conceptIds.Contains(connection.FromConceptId) &&
        conceptIds.Contains(connection.ToConceptId);

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static string CreateItemKey(RetrievalExerciseType type, IReadOnlyList<Guid> conceptIds) =>
        $"{type}\0{string.Join(',', conceptIds.Order())}";
}
