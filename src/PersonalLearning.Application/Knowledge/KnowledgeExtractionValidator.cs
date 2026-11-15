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
            throw new KnowledgeExtractionValidationException();
        }

        var conceptIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var concept in extraction.Concepts)
        {
            if (concept is null ||
                !IsIdentifier(concept.Id) ||
                !conceptIds.Add(concept.Id) ||
                !IsText(concept.Name, 200) ||
                !IsText(concept.Definition, 4_000) ||
                (concept.Explanation is not null && !IsText(concept.Explanation, 4_000)) ||
                !IsEvidence(concept.Evidence, originalContent) ||
                !IsConfidence(concept.Confidence) ||
                !IsReviewFlagsValid(concept.ReviewFlags))
            {
                throw new KnowledgeExtractionValidationException();
            }
        }

        var relationshipKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relationship in extraction.Relationships)
        {
            if (relationship is null ||
                !conceptIds.Contains(relationship.FromConceptId) ||
                !conceptIds.Contains(relationship.ToConceptId) ||
                relationship.FromConceptId == relationship.ToConceptId ||
                !Enum.IsDefined(relationship.Type) ||
                !IsEvidence(relationship.Evidence, originalContent) ||
                !IsConfidence(relationship.Confidence) ||
                !IsReviewFlagsValid(relationship.ReviewFlags) ||
                !relationshipKeys.Add($"{relationship.FromConceptId}\0{relationship.ToConceptId}\0{relationship.Type}"))
            {
                throw new KnowledgeExtractionValidationException();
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

public sealed class KnowledgeExtractionValidationException : Exception
{
    public KnowledgeExtractionValidationException()
        : base("The extraction did not satisfy the supported knowledge contract.")
    {
    }
}
