using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace ProviderBenchmark;

public enum BenchmarkValidationSubcode
{
    ContractBoundsOrEnum,
    FollowUpDisallowed,
    FollowUpFlagMismatch,
    FeedbackNotInEvidenceUsed,
    FindingDescriptionNotInEvidence,
    LearnerAnswerQuoteNotVerbatim,
    FollowUpEvidenceNotInEvidenceUsed,
    UnsupportedFactualClaim,
    ConceptEvidenceNotVerbatim,
    RelationshipEvidenceNotVerbatim,
    InvalidRelationshipEndpoint,
    DuplicateRelationship,
    DuplicateConceptId,
    MissingApplicationEvidence,
    InvalidConnectionEndpoints,
    MissingRelationshipReference,
    DuplicateSelection
}

public static class BenchmarkValidationDiagnostics
{
    public static IReadOnlyList<BenchmarkValidationSubcode> ClassifyEvaluation(
        AnswerEvaluationResult? result,
        AnswerEvaluationInput input,
        bool allowFollowUp)
    {
        ArgumentNullException.ThrowIfNull(input);

        var subcodes = new SortedSet<BenchmarkValidationSubcode>();
        if (result is null)
        {
            subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            return subcodes.ToArray();
        }

        if (result.ContractVersion != AnswerEvaluationValidator.CurrentContractVersion ||
            !Enum.IsDefined(result.Correctness) ||
            result.Completeness is null ||
            !Enum.IsDefined(result.Completeness.Value) ||
            result.ConceptualUnderstanding is null ||
            !Enum.IsDefined(result.ConceptualUnderstanding.Value) ||
            result.Relevance is null ||
            !Enum.IsDefined(result.Relevance.Value) ||
            !Enum.IsDefined(result.SuggestedRating) ||
            !double.IsFinite(result.Confidence) ||
            result.Confidence is < 0 or > 1 ||
            string.IsNullOrWhiteSpace(result.Feedback) ||
            result.Feedback.Length > 1_000 ||
            result.Omissions is null ||
            result.Misconceptions is null ||
            result.Omissions.Count > AnswerEvaluationValidator.MaximumFindingsPerCategory ||
            result.Misconceptions.Count > AnswerEvaluationValidator.MaximumFindingsPerCategory ||
            result.EvidenceUsed is null ||
            result.EvidenceUsed.Count is < 1 or > AnswerEvaluationValidator.MaximumFindingsPerCategory ||
            input.SourceEvidence is null ||
            input.SourceEvidence.Count == 0 ||
            result.EvidenceUsed.Any(evidence => string.IsNullOrWhiteSpace(evidence) || evidence.Length > 1_000))
        {
            subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
        }

        if (result.EvidenceUsed is not null &&
            !string.IsNullOrWhiteSpace(result.Feedback) &&
            !result.EvidenceUsed.Contains(result.Feedback, StringComparer.Ordinal))
        {
            subcodes.Add(BenchmarkValidationSubcode.FeedbackNotInEvidenceUsed);
        }

        if (!allowFollowUp && result.FollowUpEvidence is not null)
        {
            subcodes.Add(BenchmarkValidationSubcode.FollowUpDisallowed);
        }

        if ((result.FollowUpEvidence is null && result.FollowUpPurposeful) ||
            (result.FollowUpEvidence is not null && !result.FollowUpPurposeful))
        {
            subcodes.Add(BenchmarkValidationSubcode.FollowUpFlagMismatch);
        }

        if (result.FollowUpEvidence is not null)
        {
            if (string.IsNullOrWhiteSpace(result.FollowUpEvidence) ||
                result.FollowUpEvidence.Length > 400)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (result.EvidenceUsed is not null &&
                     !result.EvidenceUsed.Contains(result.FollowUpEvidence, StringComparer.Ordinal))
            {
                subcodes.Add(BenchmarkValidationSubcode.FollowUpEvidenceNotInEvidenceUsed);
            }
        }

        var hasSourceEvidence = input.SourceEvidence is not null && input.SourceEvidence.Count > 0;
        if (result.EvidenceUsed is not null &&
            hasSourceEvidence &&
            result.EvidenceUsed.Any(evidence =>
                !string.IsNullOrWhiteSpace(evidence) &&
                !IsEvaluationGrounded(evidence, input)))
        {
            subcodes.Add(BenchmarkValidationSubcode.UnsupportedFactualClaim);
        }

        if (result.Omissions is not null)
        {
            ClassifyEvaluationFindings(result.Omissions, input, requireLearnerAnswerQuote: false, hasSourceEvidence, subcodes);
        }

        if (result.Misconceptions is not null)
        {
            ClassifyEvaluationFindings(result.Misconceptions, input, requireLearnerAnswerQuote: true, hasSourceEvidence, subcodes);
        }

        if (subcodes.Count == 0)
        {
            try
            {
                new AnswerEvaluationValidator().Validate(result, input, allowFollowUp);
            }
            catch (InvalidAnswerEvaluationException exception)
            {
                subcodes.Add(exception.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                    ? BenchmarkValidationSubcode.UnsupportedFactualClaim
                    : BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
        }

        return subcodes.ToArray();
    }

    public static IReadOnlyList<BenchmarkValidationSubcode> ClassifyExtraction(
        KnowledgeExtractionContract? extraction,
        string originalContent)
    {
        var subcodes = new SortedSet<BenchmarkValidationSubcode>();
        if (extraction is null ||
            extraction.Version != KnowledgeExtractionVersions.Current ||
            extraction.Concepts is null ||
            extraction.Relationships is null ||
            extraction.Concepts.Count is < 1 or > 100 ||
            extraction.Relationships.Count > 200)
        {
            subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            return subcodes.ToArray();
        }

        var conceptIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var concept in extraction.Concepts)
        {
            if (concept is null)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                continue;
            }

            if (!IsIdentifier(concept.Id))
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (!conceptIds.Add(concept.Id))
            {
                subcodes.Add(BenchmarkValidationSubcode.DuplicateConceptId);
            }

            if (!IsText(concept.Name, 200) ||
                !IsText(concept.Definition, 4_000) ||
                (concept.Explanation is not null && !IsText(concept.Explanation, 4_000)) ||
                !IsConfidence(concept.Confidence) ||
                !IsReviewFlagsValid(concept.ReviewFlags))
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }

            if (!IsText(concept.Evidence, 1_000))
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (originalContent is null ||
                     !originalContent.Contains(concept.Evidence, StringComparison.Ordinal))
            {
                subcodes.Add(BenchmarkValidationSubcode.ConceptEvidenceNotVerbatim);
            }
        }

        var relationshipKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relationship in extraction.Relationships)
        {
            if (relationship is null)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                continue;
            }

            if (relationship.FromConceptId is null ||
                relationship.ToConceptId is null ||
                !conceptIds.Contains(relationship.FromConceptId) ||
                !conceptIds.Contains(relationship.ToConceptId) ||
                relationship.FromConceptId == relationship.ToConceptId)
            {
                subcodes.Add(BenchmarkValidationSubcode.InvalidRelationshipEndpoint);
            }

            if (!Enum.IsDefined(relationship.Type) ||
                !IsConfidence(relationship.Confidence) ||
                !IsReviewFlagsValid(relationship.ReviewFlags))
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (relationship.FromConceptId is not null &&
                     relationship.ToConceptId is not null &&
                     !relationshipKeys.Add($"{relationship.FromConceptId}\0{relationship.ToConceptId}\0{relationship.Type}"))
            {
                subcodes.Add(BenchmarkValidationSubcode.DuplicateRelationship);
            }

            if (!IsText(relationship.Evidence, 1_000))
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (originalContent is null ||
                     !originalContent.Contains(relationship.Evidence, StringComparison.Ordinal))
            {
                subcodes.Add(BenchmarkValidationSubcode.RelationshipEvidenceNotVerbatim);
            }
        }

        if (subcodes.Count == 0 && originalContent is not null)
        {
            try
            {
                new KnowledgeExtractionValidator().Validate(extraction, originalContent);
            }
            catch (KnowledgeExtractionValidationException)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
        }

        return subcodes.ToArray();
    }

    public static IReadOnlyList<BenchmarkValidationSubcode> ClassifyRetrieval(
        RetrievalItemGenerationContract? contract,
        string originalContent,
        IReadOnlyCollection<ApprovedRetrievalConcept> approvedConcepts,
        IReadOnlyCollection<ApprovedRetrievalConnection>? approvedConnections = null)
    {
        var subcodes = new SortedSet<BenchmarkValidationSubcode>();
        var validator = new RetrievalItemGenerationValidator();

        try
        {
            validator.ValidateKnowledge(originalContent, approvedConcepts, approvedConnections);
        }
        catch (RetrievalItemGenerationValidationException)
        {
            subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            return subcodes.ToArray();
        }

        if (contract is null ||
            contract.Version != RetrievalItemGenerationVersions.Current ||
            contract.Items is null ||
            contract.Items.Count is < 1 or > 50 ||
            approvedConcepts is null)
        {
            subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            return subcodes.ToArray();
        }

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var connectionsById = (approvedConnections ?? []).ToDictionary(connection => connection.Id);
        var itemKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in contract.Items)
        {
            if (item is null)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                continue;
            }

            var validType =
                Enum.TryParse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false, out var type) &&
                Enum.IsDefined(type) &&
                Enum.GetName(type) == item.ExerciseType;
            if (!validType)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }

            if (item.ConceptIds is null)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                continue;
            }

            var conceptCountValid = item.ConceptIds.Count is >= 1 and <= 5;
            var conceptsDistinct = item.ConceptIds.Distinct().Count() == item.ConceptIds.Count;
            var allConceptsKnown = item.ConceptIds.All(conceptsById.ContainsKey);
            if (!conceptCountValid || !conceptsDistinct || !allConceptsKnown)
            {
                subcodes.Add(validType && type == RetrievalExerciseType.Connection
                    ? BenchmarkValidationSubcode.InvalidConnectionEndpoints
                    : BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }

            if (validType)
            {
                if (type == RetrievalExerciseType.Connection)
                {
                    if (item.RelationshipId is not Guid relationshipId ||
                        !connectionsById.TryGetValue(relationshipId, out var selectedConnection))
                    {
                        subcodes.Add(BenchmarkValidationSubcode.MissingRelationshipReference);
                        if (item.ConceptIds.Count != 2)
                        {
                            subcodes.Add(BenchmarkValidationSubcode.InvalidConnectionEndpoints);
                        }
                    }
                    else if (item.ConceptIds.Count != 2 ||
                             !item.ConceptIds.Contains(selectedConnection.FromConceptId) ||
                             !item.ConceptIds.Contains(selectedConnection.ToConceptId))
                    {
                        subcodes.Add(BenchmarkValidationSubcode.InvalidConnectionEndpoints);
                    }
                }
                else
                {
                    if (item.ConceptIds.Count != 1 || item.RelationshipId is not null)
                    {
                        subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                    }

                    if (type == RetrievalExerciseType.Application &&
                        item.ConceptIds.Count == 1 &&
                        conceptsById.TryGetValue(item.ConceptIds[0], out var targetConcept) &&
                        !IsText(targetConcept.ApplicationEvidence, KnowledgeConcept.MaxApplicationEvidenceLength))
                    {
                        subcodes.Add(BenchmarkValidationSubcode.MissingApplicationEvidence);
                    }
                }

                if (conceptCountValid && conceptsDistinct && allConceptsKnown)
                {
                    var key = $"{type}\0{string.Join(',', item.ConceptIds.Order())}";
                    if (!itemKeys.Add(key))
                    {
                        subcodes.Add(BenchmarkValidationSubcode.DuplicateSelection);
                    }
                }
            }
        }

        if (subcodes.Count == 0)
        {
            try
            {
                validator.Validate(contract, originalContent, approvedConcepts, approvedConnections);
            }
            catch (RetrievalItemGenerationValidationException)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
        }

        return subcodes.ToArray();
    }

    private static void ClassifyEvaluationFindings(
        IReadOnlyList<AnswerEvaluationFinding> findings,
        AnswerEvaluationInput input,
        bool requireLearnerAnswerQuote,
        bool hasSourceEvidence,
        SortedSet<BenchmarkValidationSubcode> subcodes)
    {
        var currentAnswer = input.FollowUpAnswer ?? input.Answer;
        foreach (var finding in findings)
        {
            if (finding is null)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                continue;
            }

            if (string.IsNullOrWhiteSpace(finding.Description) ||
                finding.Description.Length > 500 ||
                string.IsNullOrWhiteSpace(finding.Evidence) ||
                finding.Evidence.Length > 1_000)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (!finding.Evidence.Contains(finding.Description, StringComparison.Ordinal))
            {
                subcodes.Add(BenchmarkValidationSubcode.FindingDescriptionNotInEvidence);
            }

            if (requireLearnerAnswerQuote && finding.LearnerAnswerQuote is null)
            {
                subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
            }
            else if (finding.LearnerAnswerQuote is not null)
            {
                if (string.IsNullOrWhiteSpace(finding.LearnerAnswerQuote) ||
                    finding.LearnerAnswerQuote.Length > 1_000)
                {
                    subcodes.Add(BenchmarkValidationSubcode.ContractBoundsOrEnum);
                }
                else if (string.IsNullOrEmpty(currentAnswer) ||
                         !currentAnswer.Contains(finding.LearnerAnswerQuote, StringComparison.Ordinal))
                {
                    subcodes.Add(BenchmarkValidationSubcode.LearnerAnswerQuoteNotVerbatim);
                }
            }

            if (!string.IsNullOrWhiteSpace(finding.Evidence) &&
                hasSourceEvidence &&
                !IsEvaluationGrounded(finding.Evidence, input))
            {
                subcodes.Add(BenchmarkValidationSubcode.UnsupportedFactualClaim);
            }
        }
    }

    private static bool IsEvaluationGrounded(string evidence, AnswerEvaluationInput input) =>
        input.SourceEvidence.Any(source => source.Contains(evidence, StringComparison.Ordinal)) ||
        input.ReferenceAnswer.Contains(evidence, StringComparison.Ordinal) ||
        input.EvaluationRubric.Contains(evidence, StringComparison.Ordinal);

    private static bool IsIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 80 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static bool IsConfidence(double confidence) =>
        double.IsFinite(confidence) && confidence is >= 0 and <= 1;

    private static bool IsReviewFlagsValid(IReadOnlyList<KnowledgeReviewFlag>? flags) =>
        flags is not null &&
        flags.All(Enum.IsDefined) &&
        flags.Distinct().Count() == flags.Count;
}
