using System.Text;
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

public sealed class KnowledgeExtractionNormalizer
{
    private const int MaxEvidenceLength = 1_000;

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

        var normalizedOriginal = BuildNormalizedText(originalContent ?? string.Empty, trackIndices: true);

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
                    originalContent ?? string.Empty,
                    normalizedOriginal,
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
                    originalContent ?? string.Empty,
                    normalizedOriginal,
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

    private static string NormalizeEvidence(
        string? evidence,
        string originalContent,
        NormalizedText normalizedOriginal,
        out bool usedFallback)
    {
        usedFallback = false;
        if (string.IsNullOrWhiteSpace(evidence))
        {
            return evidence!;
        }

        if (evidence.Length <= MaxEvidenceLength &&
            originalContent.Contains(evidence, StringComparison.Ordinal))
        {
            return evidence;
        }

        if (TryMatchNormalizedEvidence(evidence, originalContent, normalizedOriginal, out var matchedSpan))
        {
            usedFallback = true;
            return matchedSpan;
        }

        return evidence;
    }

    private static bool TryMatchNormalizedEvidence(
        string evidence,
        string originalContent,
        NormalizedText normalizedOriginal,
        out string matchedSpan)
    {
        matchedSpan = string.Empty;
        if (normalizedOriginal.Text.Length == 0)
        {
            return false;
        }

        var normalizedEvidence = BuildNormalizedText(evidence, trackIndices: false).Text;
        if (normalizedEvidence.Length == 0)
        {
            return false;
        }

        var searchStart = 0;
        while (searchStart <= normalizedOriginal.Text.Length - normalizedEvidence.Length)
        {
            var matchIndex = normalizedOriginal.Text.IndexOf(
                normalizedEvidence,
                searchStart,
                StringComparison.Ordinal);
            if (matchIndex < 0)
            {
                return false;
            }

            var startOffset = normalizedOriginal.OriginalStartIndices![matchIndex];
            var endOffset = normalizedOriginal.OriginalEndIndices![matchIndex + normalizedEvidence.Length - 1];
            var spanLength = endOffset - startOffset;
            if (spanLength is > 0 and <= MaxEvidenceLength)
            {
                matchedSpan = originalContent.Substring(startOffset, spanLength);
                return true;
            }

            searchStart = matchIndex + 1;
        }

        return false;
    }

    private static NormalizedText BuildNormalizedText(string input, bool trackIndices)
    {
        var builder = new StringBuilder(input.Length);
        var startIndices = trackIndices ? new List<int>(input.Length) : null;
        var endIndices = trackIndices ? new List<int>(input.Length) : null;

        var atLineStart = true;
        var index = 0;
        while (index < input.Length)
        {
            if (atLineStart)
            {
                index = SkipMarkdownLinePrefixes(input, index);
                atLineStart = false;
                if (index >= input.Length)
                {
                    break;
                }
            }

            var current = input[index];
            if (current is '\r' or '\n')
            {
                var newlineEnd = current == '\r' && index + 1 < input.Length && input[index + 1] == '\n'
                    ? index + 2
                    : index + 1;
                AppendCollapsedWhitespace(builder, startIndices, endIndices, index, newlineEnd);
                index = newlineEnd;
                atLineStart = true;
                continue;
            }

            if (char.IsWhiteSpace(current))
            {
                AppendCollapsedWhitespace(builder, startIndices, endIndices, index, index + 1);
                index++;
                continue;
            }

            var normalizedChar = current switch
            {
                '\u2018' or '\u2019' or '\u201A' or '\u2032' => '\'',
                '\u201C' or '\u201D' or '\u201E' or '\u2033' => '"',
                '\u2013' or '\u2014' or '\u2011' or '\u2212' => '-',
                _ => current
            };

            builder.Append(normalizedChar);
            startIndices?.Add(index);
            endIndices?.Add(index + 1);
            index++;
        }

        if (builder.Length > 0 && builder[^1] == ' ')
        {
            builder.Length--;
            if (startIndices is not null && endIndices is not null)
            {
                startIndices.RemoveAt(startIndices.Count - 1);
                endIndices.RemoveAt(endIndices.Count - 1);
            }
        }

        return new NormalizedText(
            builder.ToString(),
            startIndices?.ToArray(),
            endIndices?.ToArray());
    }

    private static void AppendCollapsedWhitespace(
        StringBuilder builder,
        List<int>? startIndices,
        List<int>? endIndices,
        int originalStart,
        int originalEnd)
    {
        if (builder.Length == 0 || builder[^1] == ' ')
        {
            return;
        }

        builder.Append(' ');
        startIndices?.Add(originalStart);
        endIndices?.Add(originalEnd);
    }

    private static int SkipMarkdownLinePrefixes(string input, int startIndex)
    {
        var index = SkipHorizontalWhitespace(input, startIndex);
        while (index < input.Length)
        {
            var current = input[index];
            if (current == '>')
            {
                if (index + 1 >= input.Length ||
                    input[index + 1] is '\r' or '\n' or '>' ||
                    IsHorizontalWhitespace(input[index + 1]))
                {
                    index = SkipHorizontalWhitespace(input, index + 1);
                    continue;
                }

                break;
            }

            if (current == '#')
            {
                var hashEnd = index;
                while (hashEnd < input.Length && input[hashEnd] == '#' && hashEnd - index < 6)
                {
                    hashEnd++;
                }

                var isValidHeading = hashEnd < input.Length
                    ? IsHorizontalWhitespace(input[hashEnd]) || input[hashEnd] is '\r' or '\n'
                    : true;
                if (isValidHeading)
                {
                    index = SkipHorizontalWhitespace(input, hashEnd);
                    continue;
                }

                break;
            }

            if (current is '-' or '*' or '+' or '•' or '◦' or '▪' &&
                index + 1 < input.Length &&
                IsHorizontalWhitespace(input[index + 1]))
            {
                index = SkipHorizontalWhitespace(input, index + 1);
                continue;
            }

            break;
        }

        return index;
    }

    private static int SkipHorizontalWhitespace(string input, int index)
    {
        while (index < input.Length && IsHorizontalWhitespace(input[index]))
        {
            index++;
        }

        return index;
    }

    private static bool IsHorizontalWhitespace(char ch) =>
        char.IsWhiteSpace(ch) && ch is not '\r' and not '\n';

    private readonly record struct NormalizedText(
        string Text,
        int[]? OriginalStartIndices,
        int[]? OriginalEndIndices);
}
