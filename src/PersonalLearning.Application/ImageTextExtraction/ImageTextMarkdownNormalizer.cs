using System.Text;

namespace PersonalLearning.Application.ImageTextExtraction;

public sealed class ImageTextMarkdownNormalizer
{
    public string Normalize(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return string.Empty;
        }

        var normalizedLineEndings = markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        var lines = normalizedLineEndings.Split('\n');
        var result = new StringBuilder(normalizedLineEndings.Length);
        var consecutiveBlankLines = 0;

        foreach (var rawLine in lines)
        {
            var trimmedEnd = rawLine.TrimEnd(' ', '\t');
            if (trimmedEnd.Length == 0)
            {
                if (result.Length > 0 && consecutiveBlankLines == 0)
                {
                    result.Append('\n');
                    consecutiveBlankLines = 1;
                }

                continue;
            }

            if (result.Length > 0)
            {
                result.Append('\n');
            }

            consecutiveBlankLines = 0;
            result.Append(NormalizeLine(trimmedEnd));
        }

        return result.ToString().TrimEnd('\n');
    }

    private static string NormalizeLine(string line)
    {
        var indentBuilder = new StringBuilder();
        var index = 0;
        while (index < line.Length)
        {
            if (line[index] == '\t')
            {
                indentBuilder.Append("  ");
                index++;
            }
            else if (line[index] == ' ')
            {
                indentBuilder.Append(' ');
                index++;
            }
            else
            {
                break;
            }
        }

        var content = line[index..];
        var normalizedContent = NormalizeBulletPrefix(content);
        return string.Concat(indentBuilder.ToString(), normalizedContent);
    }

    private static string NormalizeBulletPrefix(string content)
    {
        if (content.Length == 0)
        {
            return content;
        }

        var first = content[0];
        if (first is '•' or '◦' or '▪')
        {
            var rest = content[1..].TrimStart(' ', '\t');
            return rest.Length == 0 ? "-" : $"- {rest}";
        }

        if ((first == '*' || first == '–') &&
            content.Length >= 2 &&
            content[1] is ' ' or '\t')
        {
            var rest = content[1..].TrimStart(' ', '\t');
            return rest.Length == 0 ? "-" : $"- {rest}";
        }

        if (first == '-' &&
            content.Length >= 2 &&
            content[1] == '\t')
        {
            var rest = content[1..].TrimStart(' ', '\t');
            return rest.Length == 0 ? "-" : $"- {rest}";
        }

        return content;
    }
}
