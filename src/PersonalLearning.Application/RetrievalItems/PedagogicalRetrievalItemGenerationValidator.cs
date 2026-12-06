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
            contract.Items.Count is < 1 or > 50 ||
            approvedConcepts is null)
        {
            throw new RetrievalItemGenerationValidationException();
        }

        ValidateKnowledge(originalContent, approvedConcepts, approvedConnections);

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var connectionsById = (approvedConnections ?? []).ToDictionary(connection => connection.Id);
        var itemKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in contract.Items)
        {
            if (item is null ||
                !Enum.TryParse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false, out var type) ||
                !Enum.IsDefined(type) ||
                Enum.GetName(type) != item.ExerciseType ||
                item.ConceptIds is null ||
                item.ConceptIds.Count is < 1 or > 5 ||
                item.ConceptIds.Distinct().Count() != item.ConceptIds.Count ||
                item.ConceptIds.Any(conceptId => !conceptsById.ContainsKey(conceptId)) ||
                (type == RetrievalExerciseType.Connection &&
                 (item.ConceptIds.Count != 2 ||
                  item.RelationshipId is not Guid relationshipId ||
                  !connectionsById.TryGetValue(relationshipId, out var selectedConnection) ||
                  !HasSameEndpoints(item.ConceptIds, selectedConnection))) ||
                (type != RetrievalExerciseType.Connection &&
                 (item.ConceptIds.Count != 1 || item.RelationshipId is not null)) ||
                !itemKeys.Add(CreateItemKey(type, item.ConceptIds)))
            {
                throw new RetrievalItemGenerationValidationException();
            }

            var selectedConcepts = item.ConceptIds.Select(conceptId => conceptsById[conceptId]).ToArray();
            var selectedRelationship = item.RelationshipId is Guid id ? connectionsById[id] : null;
            if (!IsValidGeneratedContent(item, type, originalContent, selectedConcepts, selectedRelationship))
            {
                throw new RetrievalItemGenerationValidationException();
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
            approvedConcepts.Count == 0 ||
            approvedConcepts.Any(concept =>
                concept is null ||
                concept.Id == Guid.Empty ||
                !IsText(concept.Name, 200) ||
                !IsText(concept.Definition, 4_000) ||
                (concept.Explanation is not null && !IsText(concept.Explanation, 4_000)) ||
                !IsText(concept.Evidence, 1_000) ||
                !originalContent.Contains(concept.Evidence, StringComparison.Ordinal) ||
                (concept.ApplicationEvidence is not null &&
                 (!IsText(concept.ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength) ||
                  !originalContent.Contains(concept.ApplicationEvidence, StringComparison.Ordinal)))) ||
            approvedConcepts.Select(concept => concept.Id).Distinct().Count() != approvedConcepts.Count)
        {
            throw new RetrievalItemGenerationValidationException();
        }

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var connections = (approvedConnections ?? []).ToArray();
        if (connections.Any(connection =>
                connection is null ||
                connection.Id == Guid.Empty ||
                connection.FromConceptId == connection.ToConceptId ||
                !conceptsById.ContainsKey(connection.FromConceptId) ||
                !conceptsById.ContainsKey(connection.ToConceptId) ||
                !Enum.IsDefined(connection.Type) ||
                !IsText(connection.Evidence, 1_000) ||
                !originalContent.Contains(connection.Evidence, StringComparison.Ordinal)) ||
            connections.Select(connection => connection.Id).Distinct().Count() != connections.Length)
        {
            throw new RetrievalItemGenerationValidationException();
        }
    }

    private static bool IsValidGeneratedContent(
        GeneratedRetrievalItem item,
        RetrievalExerciseType type,
        string originalContent,
        IReadOnlyList<ApprovedRetrievalConcept> concepts,
        ApprovedRetrievalConnection? connection)
    {
        if (type == RetrievalExerciseType.Connection && connection is null)
        {
            return false;
        }

        var hasAnyAuthoredField =
            item.Prompt is not null ||
            item.ReferenceAnswer is not null ||
            item.EvaluationRubric is not null ||
            item.Evidence is not null;

        if (hasAnyAuthoredField)
        {
            return IsText(item.Prompt, RetrievalItem.MaximumPromptLength) &&
                IsText(item.ReferenceAnswer, RetrievalItem.MaximumReferenceAnswerLength) &&
                IsText(item.EvaluationRubric, RetrievalItem.MaximumEvaluationRubricLength) &&
                item.Evidence is { Count: >= 1 and <= 5 } &&
                item.Evidence.All(ev =>
                    IsText(ev, 1_000) &&
                    originalContent.Contains(ev, StringComparison.Ordinal));
        }

        if (type == RetrievalExerciseType.Application &&
            (concepts.Count != 1 ||
             !IsText(concepts[0].ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength)))
        {
            return false;
        }

        var prompt = RetrievalItemGenerationValidator.CreatePrompt(type, concepts, connection);
        var answer = RetrievalItemGenerationValidator.CreateReferenceAnswer(type, concepts, connection);
        var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(type, concepts);
        return IsText(prompt, RetrievalItem.MaximumPromptLength) &&
            IsText(answer, RetrievalItem.MaximumReferenceAnswerLength) &&
            IsText(rubric, RetrievalItem.MaximumEvaluationRubricLength);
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
