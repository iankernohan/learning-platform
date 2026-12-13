using System.Text.RegularExpressions;
using PersonalLearning.Application.ImageTextExtraction;

namespace ProviderBenchmark;

public sealed record MarkdownStructureSummary(
    int HeadingCount,
    IReadOnlyList<int> HeadingLevels,
    int BulletItemCount,
    int NumberedItemCount,
    int MaxIndentLevel,
    int CalloutLineCount,
    int IllegibleMarkerCount);

public sealed record ImageTextMarkdownScore(
    MarkdownStructureSummary ActualStructure,
    MarkdownStructureSummary? ReferenceStructure,
    bool HasReference,
    bool? HeadingCountMatch,
    bool? HeadingLevelsMatch,
    bool? ListStructureMatch,
    double? TokenOverlapF1,
    double? CharacterErrorRate,
    double? NormalizedCharSimilarity);

public static partial class ImageTextMarkdownScorer
{
    private static readonly ImageTextMarkdownNormalizer Normalizer = new();

    public static ImageTextMarkdownScore Score(string? actualMarkdown, string? referenceMarkdown)
    {
        var normalizedActual = Normalizer.Normalize(actualMarkdown);
        var actualStructure = AnalyzeStructure(normalizedActual);

        if (referenceMarkdown is null)
        {
            return new ImageTextMarkdownScore(
                ActualStructure: actualStructure,
                ReferenceStructure: null,
                HasReference: false,
                HeadingCountMatch: null,
                HeadingLevelsMatch: null,
                ListStructureMatch: null,
                TokenOverlapF1: null,
                CharacterErrorRate: null,
                NormalizedCharSimilarity: null);
        }

        var normalizedReference = Normalizer.Normalize(referenceMarkdown);
        var referenceStructure = AnalyzeStructure(normalizedReference);

        var headingCountMatch = actualStructure.HeadingCount == referenceStructure.HeadingCount;
        var headingLevelsMatch = actualStructure.HeadingLevels.SequenceEqual(referenceStructure.HeadingLevels);
        var listStructureMatch =
            actualStructure.BulletItemCount == referenceStructure.BulletItemCount &&
            actualStructure.NumberedItemCount == referenceStructure.NumberedItemCount &&
            actualStructure.MaxIndentLevel == referenceStructure.MaxIndentLevel;

        var tokenOverlapF1 = ComputeTokenOverlapF1(normalizedActual, normalizedReference);
        var cer = ComputeCharacterErrorRate(normalizedActual, normalizedReference);
        var similarity = Math.Max(0.0, 1.0 - cer);

        return new ImageTextMarkdownScore(
            ActualStructure: actualStructure,
            ReferenceStructure: referenceStructure,
            HasReference: true,
            HeadingCountMatch: headingCountMatch,
            HeadingLevelsMatch: headingLevelsMatch,
            ListStructureMatch: listStructureMatch,
            TokenOverlapF1: tokenOverlapF1,
            CharacterErrorRate: cer,
            NormalizedCharSimilarity: similarity);
    }

    public static MarkdownStructureSummary AnalyzeStructure(string normalizedMarkdown)
    {
        if (string.IsNullOrEmpty(normalizedMarkdown))
        {
            return new MarkdownStructureSummary(0, [], 0, 0, 0, 0, 0);
        }

        var headingLevels = new List<int>();
        var bulletCount = 0;
        var numberedCount = 0;
        var maxIndentLevel = 0;
        var calloutCount = 0;
        var illegibleCount = CountIllegibleMarkers(normalizedMarkdown);

        foreach (var line in normalizedMarkdown.Split('\n'))
        {
            var leadingSpaces = CountLeadingSpaces(line);
            var trimmed = line[leadingSpaces..];

            if (TryGetHeadingLevel(trimmed, out var level))
            {
                headingLevels.Add(level);
                continue;
            }

            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed == "-")
            {
                bulletCount++;
                maxIndentLevel = Math.Max(maxIndentLevel, leadingSpaces / 2);
                continue;
            }

            if (IsNumberedListItem(trimmed))
            {
                numberedCount++;
                maxIndentLevel = Math.Max(maxIndentLevel, leadingSpaces / 2);
                continue;
            }

            if (trimmed.StartsWith("> ", StringComparison.Ordinal) || trimmed == ">")
            {
                calloutCount++;
            }
        }

        return new MarkdownStructureSummary(
            HeadingCount: headingLevels.Count,
            HeadingLevels: headingLevels,
            BulletItemCount: bulletCount,
            NumberedItemCount: numberedCount,
            MaxIndentLevel: maxIndentLevel,
            CalloutLineCount: calloutCount,
            IllegibleMarkerCount: illegibleCount);
    }

    internal static double ComputeTokenOverlapF1(string actual, string reference)
    {
        var actualTokens = Tokenize(actual);
        var refTokens = Tokenize(reference);

        if (actualTokens.Count == 0 && refTokens.Count == 0)
        {
            return 1.0;
        }

        if (actualTokens.Count == 0 || refTokens.Count == 0)
        {
            return 0.0;
        }

        var refCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var token in refTokens)
        {
            refCounts[token] = refCounts.GetValueOrDefault(token) + 1;
        }

        var overlap = 0;
        foreach (var token in actualTokens)
        {
            if (refCounts.TryGetValue(token, out var remaining) && remaining > 0)
            {
                overlap++;
                refCounts[token] = remaining - 1;
            }
        }

        if (overlap == 0)
        {
            return 0.0;
        }

        var precision = (double)overlap / actualTokens.Count;
        var recall = (double)overlap / refTokens.Count;
        return (2.0 * precision * recall) / (precision + recall);
    }

    internal static double ComputeCharacterErrorRate(string actual, string reference)
    {
        if (reference.Length == 0)
        {
            return actual.Length == 0 ? 0.0 : 1.0;
        }

        var distance = ComputeLevenshteinDistance(actual, reference);
        return (double)distance / Math.Max(actual.Length, reference.Length);
    }

    private static int ComputeLevenshteinDistance(string source, string target)
    {
        if (source.Length == 0)
        {
            return target.Length;
        }

        if (target.Length == 0)
        {
            return source.Length;
        }

        // Keep DP memory bounded by iterating over the shorter string as columns.
        if (source.Length < target.Length)
        {
            (source, target) = (target, source);
        }

        var previous = new int[target.Length + 1];
        var current = new int[target.Length + 1];

        for (var j = 0; j <= target.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= source.Length; i++)
        {
            current[0] = i;
            var sourceChar = source[i - 1];
            for (var j = 1; j <= target.Length; j++)
            {
                var cost = sourceChar == target[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[target.Length];
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        foreach (Match match in WordTokenRegex().Matches(text))
        {
            tokens.Add(match.Value.ToLowerInvariant());
        }

        return tokens;
    }

    private static int CountLeadingSpaces(string line)
    {
        var count = 0;
        while (count < line.Length && line[count] == ' ')
        {
            count++;
        }

        return count;
    }

    private static bool TryGetHeadingLevel(string trimmedLine, out int level)
    {
        level = 0;
        while (level < trimmedLine.Length && level < 6 && trimmedLine[level] == '#')
        {
            level++;
        }

        return level > 0 &&
               trimmedLine.Length > level &&
               trimmedLine[level] == ' ';
    }

    private static bool IsNumberedListItem(string trimmedLine)
    {
        var index = 0;
        while (index < trimmedLine.Length && char.IsAsciiDigit(trimmedLine[index]))
        {
            index++;
        }

        return index > 0 &&
               index + 1 < trimmedLine.Length &&
               trimmedLine[index] == '.' &&
               trimmedLine[index + 1] == ' ';
    }

    private static int CountIllegibleMarkers(string text)
    {
        const string marker = "[illegible]";
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(marker, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            index += marker.Length;
        }

        return count;
    }

    [GeneratedRegex(@"\[illegible\]|[A-Za-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordTokenRegex();
}
