using System.Text;

namespace PersonalLearning.Application.Ai;

public sealed class SourceEvidenceGrounder
{
    public const int MaxEvidenceLength = 1_000;

    public PreparedSource Prepare(string? originalContent)
    {
        var content = originalContent ?? string.Empty;
        var normalized = BuildNormalizedText(content, trackIndices: true);
        return new PreparedSource(content, normalized);
    }

    public bool TryGround(
        string? evidence,
        PreparedSource source,
        out string groundedEvidence,
        out bool usedNormalizedFallback)
    {
        usedNormalizedFallback = false;
        if (string.IsNullOrWhiteSpace(evidence))
        {
            groundedEvidence = evidence ?? string.Empty;
            return false;
        }

        if (evidence.Length <= MaxEvidenceLength &&
            source.OriginalContent.Contains(evidence, StringComparison.Ordinal))
        {
            groundedEvidence = evidence;
            return true;
        }

        if (TryMatchNormalizedEvidence(
                evidence,
                source.OriginalContent,
                source.Normalized,
                out var matchedSpan))
        {
            groundedEvidence = matchedSpan;
            usedNormalizedFallback = true;
            return true;
        }

        groundedEvidence = evidence;
        return false;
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

    public readonly record struct PreparedSource
    {
        internal PreparedSource(string originalContent, NormalizedText normalized)
        {
            OriginalContent = originalContent;
            Normalized = normalized;
        }

        public string OriginalContent { get; }

        internal NormalizedText Normalized { get; }
    }

    internal readonly record struct NormalizedText(
        string Text,
        int[]? OriginalStartIndices,
        int[]? OriginalEndIndices);
}
