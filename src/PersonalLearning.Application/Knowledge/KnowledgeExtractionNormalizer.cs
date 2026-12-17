using PersonalLearning.Application.Ai;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.Knowledge;

public sealed record KnowledgeExtractionNormalizationResult(
    KnowledgeExtractionContract? Extraction,
    IReadOnlySet<string> NormalizedEvidenceConceptIds,
    IReadOnlySet<(string FromConceptId, string ToConceptId, KnowledgeRelationshipType Type)> NormalizedEvidenceRelationshipKeys)
{
    public bool UsedNormalizedEvidenceFallback(ExtractedConcept concept) =>
        concept.Id is not null && NormalizedEvidenceConceptIds.Contains(concept.Id);

    public bool UsedNormalizedEvidenceFallback(ExtractedRelationship relationship) =>
        relationship.FromConceptId is not null &&
        relationship.ToConceptId is not null &&
        NormalizedEvidenceRelationshipKeys.Contains(
            (relationship.FromConceptId, relationship.ToConceptId, relationship.Type));
}

public sealed class KnowledgeExtractionNormalizer(SourceEvidenceGrounder? grounder = null)
{
    private readonly SourceEvidenceGrounder _grounder = grounder ?? new SourceEvidenceGrounder();

    public KnowledgeExtractionNormalizationResult Normalize(
        KnowledgeExtractionContract? extraction,
        string originalContent)
    {
        var normalizedConceptIds = new HashSet<string>(StringComparer.Ordinal);
        var normalizedRelationshipKeys = new HashSet<(string FromConceptId, string ToConceptId, KnowledgeRelationshipType Type)>();

        if (extraction is null)
        {
            return new KnowledgeExtractionNormalizationResult(
                null,
                normalizedConceptIds,
                normalizedRelationshipKeys);
        }

        var preparedSource = _grounder.Prepare(originalContent);

        IReadOnlyList<ExtractedConcept>? normalizedConcepts = null;
        var validConceptIds = new HashSet<string>(StringComparer.Ordinal);
        if (extraction.Concepts is not null)
        {
            var conceptList = new List<ExtractedConcept>(extraction.Concepts.Count);
            foreach (var concept in extraction.Concepts)
            {
                if (concept is null)
                {
                    conceptList.Add(null!);
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(concept.Id))
                {
                    validConceptIds.Add(concept.Id);
                }

                var explanation = NormalizeOptionalText(concept.Explanation);
                var reviewFlags = NormalizeReviewFlags(concept.ReviewFlags);
                var evidence = NormalizeEvidence(
                    concept.Evidence,
                    preparedSource,
                    out var usedFallback);

                if (usedFallback && concept.Id is not null)
                {
                    normalizedConceptIds.Add(concept.Id);
                }

                conceptList.Add(concept with
                {
                    Explanation = explanation,
                    Evidence = evidence,
                    ReviewFlags = reviewFlags
                });
            }

            normalizedConcepts = conceptList.ToArray();
        }

        IReadOnlyList<ExtractedRelationship>? normalizedRelationships = null;
        if (extraction.Relationships is not null)
        {
            var relationshipList = new List<ExtractedRelationship>(extraction.Relationships.Count);
            var seenRelationships = new HashSet<(string FromConceptId, string ToConceptId, KnowledgeRelationshipType Type)>();

            foreach (var relationship in extraction.Relationships)
            {
                if (relationship is null)
                {
                    relationshipList.Add(null!);
                    continue;
                }

                if (relationship.FromConceptId is null ||
                    relationship.ToConceptId is null ||
                    !validConceptIds.Contains(relationship.FromConceptId) ||
                    !validConceptIds.Contains(relationship.ToConceptId))
                {
                    continue;
                }

                if (string.Equals(relationship.FromConceptId, relationship.ToConceptId, StringComparison.Ordinal))
                {
                    continue;
                }

                var key = (relationship.FromConceptId, relationship.ToConceptId, relationship.Type);
                if (!seenRelationships.Add(key))
                {
                    continue;
                }

                var reviewFlags = NormalizeReviewFlags(relationship.ReviewFlags);
                var evidence = NormalizeEvidence(
                    relationship.Evidence,
                    preparedSource,
                    out var usedFallback);

                if (usedFallback)
                {
                    normalizedRelationshipKeys.Add(key);
                }

                relationshipList.Add(relationship with
                {
                    Evidence = evidence,
                    ReviewFlags = reviewFlags
                });
            }

            normalizedRelationships = relationshipList.ToArray();
        }

        var normalizedExtraction = extraction with
        {
            Concepts = normalizedConcepts!,
            Relationships = normalizedRelationships!,
            SuggestedSubject = NormalizeOptionalText(extraction.SuggestedSubject),
            SuggestedTopic = NormalizeOptionalText(extraction.SuggestedTopic),
            SuggestedTags = NormalizeSuggestedTags(extraction.SuggestedTags)
        };

        return new KnowledgeExtractionNormalizationResult(
            normalizedExtraction,
            normalizedConceptIds,
            normalizedRelationshipKeys);
    }

    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IReadOnlyList<string>? NormalizeSuggestedTags(IReadOnlyList<string>? tags)
    {
        if (tags is null)
        {
            return null;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>(tags.Count);
        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                continue;
            }

            var trimmed = tag.Trim();
            if (seen.Add(trimmed))
            {
                normalized.Add(trimmed);
            }
        }

        return normalized.ToArray();
    }

    private static IReadOnlyList<KnowledgeReviewFlag> NormalizeReviewFlags(IReadOnlyList<KnowledgeReviewFlag>? flags) =>
        flags is null ? null! : flags.Distinct().ToArray();

    private string NormalizeEvidence(
        string? evidence,
        SourceEvidenceGrounder.PreparedSource preparedSource,
        out bool usedFallback)
    {
        if (_grounder.TryGround(evidence, preparedSource, out var grounded, out usedFallback))
        {
            return grounded;
        }

        return evidence!;
    }
}
