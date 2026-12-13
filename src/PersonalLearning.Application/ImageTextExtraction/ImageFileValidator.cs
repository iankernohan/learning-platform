using System.Text;

namespace PersonalLearning.Application.ImageTextExtraction;

public sealed class ImageFileValidator(ImageTextExtractionOptions options)
{
    public const int MaxHintLength = 120;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public ValidatedImageFile Validate(
        ReadOnlySpan<byte> imageBytes,
        string? declaredMimeType,
        string? subject,
        string? topic)
    {
        if (imageBytes.IsEmpty)
        {
            throw new InvalidImageFileException(
                ImageFileValidationError.EmptyFile,
                "An image file with non-empty content is required.");
        }

        if (imageBytes.Length > options.MaxImageBytes)
        {
            throw new InvalidImageFileException(
                ImageFileValidationError.FileTooLarge,
                $"Image size exceeds the maximum allowed {options.MaxImageBytes} bytes.");
        }

        var normalizedMimeType = NormalizeMimeType(declaredMimeType);
        if (normalizedMimeType is null ||
            !ImageTextExtractionOptions.AllowedMimeTypes.Contains(normalizedMimeType, StringComparer.Ordinal))
        {
            throw new InvalidImageFileException(
                ImageFileValidationError.UnsupportedMediaType,
                "Only image/jpeg, image/png, and image/webp uploads are supported.");
        }

        if (!MatchesMagicBytes(imageBytes, normalizedMimeType))
        {
            throw new InvalidImageFileException(
                ImageFileValidationError.InvalidImageSignature,
                "The uploaded file signature does not match the declared image media type.");
        }

        return new ValidatedImageFile(
            normalizedMimeType,
            SanitizeHint(subject),
            SanitizeHint(topic));
    }

    public static string? SanitizeHint(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(Math.Min(value.Length, MaxHintLength));
        foreach (var ch in value)
        {
            if (!char.IsControl(ch))
            {
                builder.Append(ch);
            }
        }

        var trimmed = builder.ToString().Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        return trimmed.Length <= MaxHintLength
            ? trimmed
            : trimmed[..MaxHintLength].TrimEnd();
    }

    private static string? NormalizeMimeType(string? mimeType)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
        {
            return null;
        }

        var semicolonIndex = mimeType.IndexOf(';');
        var mediaType = semicolonIndex >= 0 ? mimeType[..semicolonIndex] : mimeType;
        var trimmed = mediaType.Trim().ToLowerInvariant();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static bool MatchesMagicBytes(ReadOnlySpan<byte> bytes, string mimeType) =>
        mimeType switch
        {
            "image/jpeg" => bytes.Length >= 3 &&
                            bytes[0] == 0xFF &&
                            bytes[1] == 0xD8 &&
                            bytes[2] == 0xFF,
            "image/png" => bytes.Length >= PngSignature.Length &&
                           bytes[..PngSignature.Length].SequenceEqual(PngSignature),
            "image/webp" => bytes.Length >= 12 &&
                            bytes[0] == (byte)'R' &&
                            bytes[1] == (byte)'I' &&
                            bytes[2] == (byte)'F' &&
                            bytes[3] == (byte)'F' &&
                            bytes[8] == (byte)'W' &&
                            bytes[9] == (byte)'E' &&
                            bytes[10] == (byte)'B' &&
                            bytes[11] == (byte)'P',
            _ => false
        };
}

public sealed record ValidatedImageFile(
    string MimeType,
    string? Subject,
    string? Topic);

public enum ImageFileValidationError
{
    EmptyFile,
    FileTooLarge,
    UnsupportedMediaType,
    InvalidImageSignature
}

public sealed class InvalidImageFileException(
    ImageFileValidationError error,
    string message) : Exception(message)
{
    public ImageFileValidationError Error { get; } = error;
}
