using PersonalLearning.Application.Ai;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class RetrievalItemGenerationNormalizer(SourceEvidenceGrounder? grounder = null)
{
    private const int MaximumItems = 50;
    private readonly SourceEvidenceGrounder _grounder = grounder ?? new SourceEvidenceGrounder();

    public RetrievalItemGenerationContract Normalize(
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

        if (string.IsNullOrEmpty(originalContent) ||
            approvedConcepts.Count == 0)
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.InvalidKnowledgeInput);
        }

        var conceptsById = new Dictionary<Guid, ApprovedRetrievalConcept>(approvedConcepts.Count);
        foreach (var concept in approvedConcepts)
        {
            if (concept is null || concept.Id == Guid.Empty || !conceptsById.TryAdd(concept.Id, concept))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidKnowledgeInput);
            }
        }

        var connections = approvedConnections ?? [];
        var connectionsById = new Dictionary<Guid, ApprovedRetrievalConnection>(connections.Count);
        foreach (var connection in connections)
        {
            if (connection is null || connection.Id == Guid.Empty || !connectionsById.TryAdd(connection.Id, connection))
            {
                throw new RetrievalItemGenerationValidationException(
                    RetrievalItemGenerationValidationReason.InvalidKnowledgeInput);
            }
        }

        var preparedSource = _grounder.Prepare(originalContent);
        var normalizedItems = new List<GeneratedRetrievalItem>(Math.Min(contract.Items.Count, MaximumItems));
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        RetrievalItemGenerationValidationReason? primaryRejectionReason = null;

        foreach (var item in contract.Items)
        {
            if (!TryNormalizeItem(
                    item,
                    preparedSource,
                    conceptsById,
                    connectionsById,
                    out var normalizedItem,
                    out var itemKey,
                    out var failureReason))
            {
                primaryRejectionReason ??= failureReason;
                continue;
            }

            if (!seenKeys.Add(itemKey))
            {
                primaryRejectionReason ??= RetrievalItemGenerationValidationReason.DuplicateItemKey;
                continue;
            }

            normalizedItems.Add(normalizedItem);
            if (normalizedItems.Count == MaximumItems)
            {
                break;
            }
        }

        if (normalizedItems.Count == 0)
        {
            throw new RetrievalItemGenerationValidationException(
                primaryRejectionReason ?? RetrievalItemGenerationValidationReason.InvalidContractEnvelope);
        }

        return contract with
        {
            Items = normalizedItems.ToArray()
        };
    }

    private bool TryNormalizeItem(
        GeneratedRetrievalItem? item,
        SourceEvidenceGrounder.PreparedSource preparedSource,
        IReadOnlyDictionary<Guid, ApprovedRetrievalConcept> conceptsById,
        IReadOnlyDictionary<Guid, ApprovedRetrievalConnection> connectionsById,
        out GeneratedRetrievalItem normalizedItem,
        out string itemKey,
        out RetrievalItemGenerationValidationReason failureReason)
    {
        normalizedItem = null!;
        itemKey = string.Empty;
        failureReason = RetrievalItemGenerationValidationReason.Unknown;

        if (item is null)
        {
            failureReason = RetrievalItemGenerationValidationReason.InvalidContractEnvelope;
            return false;
        }

        if (!Enum.TryParse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false, out var type) ||
            !Enum.IsDefined(type) ||
            Enum.GetName(type) != item.ExerciseType)
        {
            failureReason = RetrievalItemGenerationValidationReason.InvalidExerciseType;
            return false;
        }

        if (item.ConceptIds is null ||
            item.ConceptIds.Count is < 1 or > 5 ||
            item.ConceptIds.Distinct().Count() != item.ConceptIds.Count ||
            item.ConceptIds.Any(conceptId => !conceptsById.ContainsKey(conceptId)))
        {
            failureReason = RetrievalItemGenerationValidationReason.InvalidConceptSelection;
            return false;
        }

        if (type == RetrievalExerciseType.Connection)
        {
            if (item.ConceptIds.Count != 2 ||
                item.RelationshipId is not Guid relationshipId ||
                !connectionsById.TryGetValue(relationshipId, out var selectedConnection) ||
                !HasSameEndpoints(item.ConceptIds, selectedConnection))
            {
                failureReason = RetrievalItemGenerationValidationReason.InvalidConnectionSelection;
                return false;
            }
        }
        else
        {
            if (item.ConceptIds.Count != 1)
            {
                failureReason = RetrievalItemGenerationValidationReason.InvalidConceptSelection;
                return false;
            }

            if (item.RelationshipId is not null)
            {
                failureReason = RetrievalItemGenerationValidationReason.InvalidConnectionSelection;
                return false;
            }
        }

        var selectedConcepts = item.ConceptIds.Select(conceptId => conceptsById[conceptId]).ToArray();
        var selectedRelationship = item.RelationshipId is Guid id ? connectionsById[id] : null;
        if (type == RetrievalExerciseType.Connection && selectedRelationship is null)
        {
            failureReason = RetrievalItemGenerationValidationReason.InvalidConnectionSelection;
            return false;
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
                failureReason = RetrievalItemGenerationValidationReason.InvalidAuthoredContent;
                return false;
            }

            var groundedEvidence = new List<string>(item.Evidence.Count);
            var seenEvidence = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ev in item.Evidence)
            {
                if (string.IsNullOrWhiteSpace(ev))
                {
                    failureReason = RetrievalItemGenerationValidationReason.InvalidAuthoredContent;
                    return false;
                }

                if (!_grounder.TryGround(ev, preparedSource, out var groundedSpan, out _))
                {
                    failureReason = RetrievalItemGenerationValidationReason.ItemEvidenceNotFound;
                    return false;
                }

                if (seenEvidence.Add(groundedSpan))
                {
                    groundedEvidence.Add(groundedSpan);
                }
            }

            normalizedItem = item with
            {
                Evidence = groundedEvidence.ToArray()
            };
        }
        else
        {
            if (type == RetrievalExerciseType.Application &&
                (selectedConcepts.Length != 1 ||
                 !IsText(selectedConcepts[0].ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength)))
            {
                failureReason = RetrievalItemGenerationValidationReason.MissingApplicationEvidence;
                return false;
            }

            var prompt = RetrievalItemGenerationValidator.CreatePrompt(type, selectedConcepts, selectedRelationship);
            var answer = RetrievalItemGenerationValidator.CreateReferenceAnswer(type, selectedConcepts, selectedRelationship);
            var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(type, selectedConcepts);
            if (!IsText(prompt, RetrievalItem.MaximumPromptLength) ||
                !IsText(answer, RetrievalItem.MaximumReferenceAnswerLength) ||
                !IsText(rubric, RetrievalItem.MaximumEvaluationRubricLength))
            {
                failureReason = RetrievalItemGenerationValidationReason.InvalidAuthoredContent;
                return false;
            }

            normalizedItem = item;
        }

        itemKey = CreateItemKey(type, item.ConceptIds);
        return true;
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
