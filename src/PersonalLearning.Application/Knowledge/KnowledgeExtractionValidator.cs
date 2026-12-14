using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeExtractionValidator
{
    public void Validate(KnowledgeExtractionContract? extraction, string originalContent)
    {
        if (extraction is null ||
            extraction.Version != KnowledgeExtractionVersions.Current ||
            extraction.Concepts is null ||
            extraction.Relationships is null ||
            extraction.Concepts.Count is < 1 or > 100 ||
            extraction.Relationships.Count > 200)
        {
            throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidContractEnvelope);
        }

        var conceptIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var concept in extraction.Concepts)
        {
            if (concept is null)
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidContractEnvelope);
            }

            if (!IsIdentifier(concept.Id))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidConceptId);
            }

            if (!conceptIds.Add(concept.Id))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.DuplicateConceptId);
            }

            if (!IsText(concept.Name, 200) ||
                !IsText(concept.Definition, 4_000) ||
                (concept.Explanation is not null && !IsText(concept.Explanation, 4_000)) ||
                !IsText(concept.Evidence, 1_000))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidConceptField);
            }

            if (!originalContent.Contains(concept.Evidence, StringComparison.Ordinal))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.ConceptEvidenceNotFound);
            }

            if (!IsConfidence(concept.Confidence))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidConceptConfidence);
            }

            if (!IsReviewFlagsValid(concept.ReviewFlags))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidConceptReviewFlags);
            }
        }

        var relationshipKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relationship in extraction.Relationships)
        {
            if (relationship is null)
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidContractEnvelope);
            }

            if (!conceptIds.Contains(relationship.FromConceptId) ||
                !conceptIds.Contains(relationship.ToConceptId))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidRelationshipEndpoints);
            }

            if (relationship.FromConceptId == relationship.ToConceptId)
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.SelfRelationship);
            }

            if (!Enum.IsDefined(relationship.Type))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidRelationshipType);
            }

            if (!IsEvidence(relationship.Evidence, originalContent))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.RelationshipEvidenceNotFound);
            }

            if (!IsConfidence(relationship.Confidence))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidRelationshipConfidence);
            }

            if (!IsReviewFlagsValid(relationship.ReviewFlags))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.InvalidRelationshipReviewFlags);
            }

            if (!relationshipKeys.Add($"{relationship.FromConceptId}\0{relationship.ToConceptId}\0{relationship.Type}"))
            {
                throw new KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason.DuplicateRelationship);
            }
        }
    }

    private static bool IsIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 80 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static bool IsEvidence(string? evidence, string originalContent) =>
        evidence is not null &&
        IsText(evidence, 1_000) &&
        originalContent.Contains(evidence, StringComparison.Ordinal);

    private static bool IsConfidence(double confidence) =>
        double.IsFinite(confidence) && confidence is >= 0 and <= 1;

    private static bool IsReviewFlagsValid(IReadOnlyList<KnowledgeReviewFlag>? flags) =>
        flags is not null &&
        flags.All(Enum.IsDefined) &&
        flags.Distinct().Count() == flags.Count;
}

public enum KnowledgeExtractionValidationReason
{
    InvalidContractEnvelope = 0,
    InvalidConceptId,
    DuplicateConceptId,
    InvalidConceptField,
    ConceptEvidenceNotFound,
    InvalidConceptConfidence,
    InvalidConceptReviewFlags,
    InvalidRelationshipEndpoints,
    SelfRelationship,
    DuplicateRelationship,
    InvalidRelationshipType,
    RelationshipEvidenceNotFound,
    InvalidRelationshipConfidence,
    InvalidRelationshipReviewFlags,
    InvalidSuggestedMetadata,
    InvalidSuggestedTags
}

public sealed class KnowledgeExtractionValidationException : Exception
{
    public KnowledgeExtractionValidationException()
        : this(KnowledgeExtractionValidationReason.InvalidContractEnvelope)
    {
    }

    public KnowledgeExtractionValidationException(KnowledgeExtractionValidationReason reason)
        : base("The extraction did not satisfy the supported knowledge contract.")
    {
        Reason = reason;
    }

    public KnowledgeExtractionValidationReason Reason { get; }
}
