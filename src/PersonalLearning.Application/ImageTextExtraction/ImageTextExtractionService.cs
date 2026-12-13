using System.Text;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;

namespace PersonalLearning.Application.ImageTextExtraction;

public sealed class ImageTextExtractionService(
    ICurrentUser currentUser,
    IProviderConsentGate providerConsentGate,
    IImageTextExtractor extractor,
    ImageFileValidator validator,
    ImageTextMarkdownNormalizer normalizer)
{
    public const int MaxWarnings = 20;
    public const int MaxWarningLength = 500;
    public const int MaxExtractedMarkdownLength = 100_000;

    public async Task<ImageTextExtractionResult> ExtractAsync(
        ReadOnlyMemory<byte> imageBytes,
        string? mimeType,
        string? subject,
        string? topic,
        bool highAccuracy,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(currentUser.Subject))
        {
            throw new UnauthorizedAccessException("Authenticated user subject is required.");
        }

        var validated = validator.Validate(imageBytes.Span, mimeType, subject, topic);

        await providerConsentGate.EnsureGrantedAsync(cancellationToken);

        var rawResult = await extractor.ExtractAsync(
            new ImageTextExtractionRequest(
                imageBytes,
                validated.MimeType,
                validated.Subject,
                validated.Topic,
                highAccuracy),
            cancellationToken);

        if (rawResult is null ||
            rawResult.ExtractedMarkdown is null ||
            rawResult.Warnings is null ||
            string.IsNullOrWhiteSpace(rawResult.ModelUsed))
        {
            throw new ImageTextExtractionValidationException();
        }

        var normalizedMarkdown = normalizer.Normalize(rawResult.ExtractedMarkdown);
        if (normalizedMarkdown.Length > MaxExtractedMarkdownLength)
        {
            throw new ImageTextExtractionValidationException();
        }

        var sanitizedWarnings = SanitizeWarnings(rawResult.Warnings);

        return new ImageTextExtractionResult(
            normalizedMarkdown,
            sanitizedWarnings,
            rawResult.HasIllegibleText,
            rawResult.ModelUsed.Trim());
    }

    private static IReadOnlyList<string> SanitizeWarnings(IReadOnlyList<string> warnings)
    {
        if (warnings.Count == 0)
        {
            return Array.Empty<string>();
        }

        var sanitized = new List<string>(Math.Min(warnings.Count, MaxWarnings));
        foreach (var warning in warnings)
        {
            if (warning is null)
            {
                throw new ImageTextExtractionValidationException();
            }

            var cleaned = StripControlChars(warning).Trim();
            if (cleaned.Length == 0)
            {
                continue;
            }

            if (cleaned.Length > MaxWarningLength)
            {
                cleaned = cleaned[..MaxWarningLength].TrimEnd();
            }

            sanitized.Add(cleaned);
            if (sanitized.Count >= MaxWarnings)
            {
                break;
            }
        }

        return sanitized;
    }

    private static string StripControlChars(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (!char.IsControl(ch))
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }
}
