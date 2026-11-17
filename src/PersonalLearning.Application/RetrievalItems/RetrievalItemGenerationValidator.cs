using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class RetrievalItemGenerationValidator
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
            if (!IsValidGeneratedContent(type, selectedConcepts, selectedRelationship))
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

    public static string CreatePrompt(
        RetrievalExerciseType type,
        IReadOnlyList<ApprovedRetrievalConcept> concepts,
        ApprovedRetrievalConnection? connection = null)
    {
        var names = string.Join(", ", concepts.Select(concept => concept.Name));
        return type switch
        {
            RetrievalExerciseType.Recall => $"What is {names}?",
            RetrievalExerciseType.Explanation => $"Explain {names} in your own words.",
            RetrievalExerciseType.Application when concepts.Count == 1 =>
                $"Apply {concepts[0].Name} to this source-grounded example: \"{GetApplicationEvidence(concepts)}\".",
            RetrievalExerciseType.Connection when connection is not null =>
                $"What approved relationship does " +
                $"{concepts.Single(concept => concept.Id == connection.FromConceptId).Name} have with " +
                $"{concepts.Single(concept => concept.Id == connection.ToConceptId).Name}?",
            RetrievalExerciseType.Connection => throw new ArgumentException(
                "A connection exercise requires an approved relationship.",
                nameof(connection)),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
    }

    public static string CreateReferenceAnswer(
        RetrievalExerciseType type,
        IReadOnlyList<ApprovedRetrievalConcept> concepts,
        ApprovedRetrievalConnection? connection = null) =>
        type switch
        {
            RetrievalExerciseType.Recall => string.Join(
                Environment.NewLine,
                concepts.Select(concept => $"{concept.Name}: {concept.Definition}")),
            RetrievalExerciseType.Explanation => string.Join(
                Environment.NewLine,
                concepts.Select(concept => string.IsNullOrWhiteSpace(concept.Explanation)
                    ? $"{concept.Name}: {concept.Definition}"
                    : $"{concept.Name}: {concept.Definition}{Environment.NewLine}{concept.Explanation}")),
            RetrievalExerciseType.Application when concepts.Count == 1 =>
                $"{concepts[0].Name}: {GetApplicationEvidence(concepts)}",
            RetrievalExerciseType.Connection when connection is not null =>
                $"{concepts.Single(concept => concept.Id == connection.FromConceptId).Name} " +
                $"{GetRelationshipPhrase(connection.Type)} " +
                $"{concepts.Single(concept => concept.Id == connection.ToConceptId).Name}.",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    public static string CreateEvaluationRubric(
        RetrievalExerciseType type,
        IReadOnlyList<ApprovedRetrievalConcept>? concepts = null) =>
        type switch
        {
            RetrievalExerciseType.Recall => "Award credit when the answer accurately states the approved definition.",
            RetrievalExerciseType.Explanation => "Award credit when the answer accurately explains the approved concept.",
            RetrievalExerciseType.Application when concepts?.Count == 1 =>
                $"Award credit when the answer applies {concepts[0].Name} consistently with the approved application evidence: " +
                $"{GetApplicationEvidence(concepts)}. Do not award credit for unsupported details.",
            RetrievalExerciseType.Application => throw new ArgumentException(
                "Application exercises require approved application-specific evidence.",
                nameof(concepts)),
            RetrievalExerciseType.Connection =>
                "Award credit only for identifying the selected approved relationship between the linked concepts. Do not award credit for denying the relationship or stating an unsupported alternative.",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    private static bool IsValidGeneratedContent(
        RetrievalExerciseType type,
        IReadOnlyList<ApprovedRetrievalConcept> concepts,
        ApprovedRetrievalConnection? connection)
    {
        if (type == RetrievalExerciseType.Application &&
            (concepts.Count != 1 ||
             !IsText(concepts[0].ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength)))
        {
            return false;
        }

        if (type == RetrievalExerciseType.Connection && connection is null)
        {
            return false;
        }

        var prompt = CreatePrompt(type, concepts, connection);
        var answer = CreateReferenceAnswer(type, concepts, connection);
        var rubric = CreateEvaluationRubric(type, concepts);
        return IsText(prompt, RetrievalItem.MaximumPromptLength) &&
            IsText(answer, RetrievalItem.MaximumReferenceAnswerLength) &&
            IsText(rubric, RetrievalItem.MaximumEvaluationRubricLength);
    }

    private static string GetApplicationEvidence(IReadOnlyList<ApprovedRetrievalConcept> concepts)
    {
        if (concepts.Count != 1 ||
            !IsText(concepts[0].ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength))
        {
            throw new ArgumentException(
                "Application exercises require approved application-specific evidence.",
                nameof(concepts));
        }

        return concepts[0].ApplicationEvidence!;
    }

    private static bool HasSameEndpoints(
        IReadOnlyList<Guid> conceptIds,
        ApprovedRetrievalConnection connection) =>
        conceptIds.Contains(connection.FromConceptId) &&
        conceptIds.Contains(connection.ToConceptId);

    private static string GetRelationshipPhrase(KnowledgeRelationshipType type) =>
        type switch
        {
            KnowledgeRelationshipType.Uses => "uses",
            KnowledgeRelationshipType.DependsOn => "depends on",
            KnowledgeRelationshipType.ExampleOf => "is an example of",
            KnowledgeRelationshipType.ContrastsWith => "contrasts with",
            KnowledgeRelationshipType.PartOf => "is part of",
            KnowledgeRelationshipType.RelatedTo => "is related to",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static string CreateItemKey(RetrievalExerciseType type, IReadOnlyList<Guid> conceptIds) =>
        $"{type}\0{string.Join(',', conceptIds.Order())}";
}

public sealed class RetrievalItemGenerationValidationException : Exception
{
    public RetrievalItemGenerationValidationException()
        : base("The generator output did not satisfy the supported retrieval item contract.")
    {
    }
}
