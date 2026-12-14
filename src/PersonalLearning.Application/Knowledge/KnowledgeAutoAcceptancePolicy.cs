namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeAutoAcceptancePolicy
{
    public const double ConfidenceThreshold = 0.80;

    public bool IsEligible(ExtractedConcept concept, string originalContent) =>
        IsEligible(concept, originalContent, usedNormalizedEvidenceFallback: false);

    public bool IsEligible(
        ExtractedConcept concept,
        string originalContent,
        bool usedNormalizedEvidenceFallback) =>
        !usedNormalizedEvidenceFallback &&
        concept.Confidence >= ConfidenceThreshold &&
        concept.ReviewFlags.Count == 0 &&
        !string.IsNullOrWhiteSpace(concept.Evidence) &&
        originalContent.Contains(concept.Evidence, StringComparison.Ordinal);

    public bool IsEligible(ExtractedRelationship relationship, string originalContent) =>
        IsEligible(relationship, originalContent, usedNormalizedEvidenceFallback: false);

    public bool IsEligible(
        ExtractedRelationship relationship,
        string originalContent,
        bool usedNormalizedEvidenceFallback) =>
        !usedNormalizedEvidenceFallback &&
        relationship.Confidence >= ConfidenceThreshold &&
        relationship.ReviewFlags.Count == 0 &&
        !string.IsNullOrWhiteSpace(relationship.Evidence) &&
        originalContent.Contains(relationship.Evidence, StringComparison.Ordinal);
}
