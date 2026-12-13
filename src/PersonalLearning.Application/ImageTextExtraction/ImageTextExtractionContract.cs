namespace PersonalLearning.Application.ImageTextExtraction;

public interface IImageTextExtractor
{
    Task<ImageTextExtractionResult> ExtractAsync(
        ImageTextExtractionRequest request,
        CancellationToken cancellationToken);
}

public sealed record ImageTextExtractionRequest(
    ReadOnlyMemory<byte> ImageBytes,
    string MimeType,
    string? Subject,
    string? Topic,
    bool HighAccuracy);

public sealed record ImageTextExtractionResult(
    string ExtractedMarkdown,
    IReadOnlyList<string> Warnings,
    bool HasIllegibleText,
    string ModelUsed);

public sealed class ImageTextExtractionOptions
{
    public const int DefaultMaxImageBytes = 4_194_304;
    public const int DefaultMaxPagesPerBatch = 8;

    public static readonly IReadOnlyList<string> AllowedMimeTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp"
    ];

    public ImageTextExtractionOptions(
        int maxImageBytes = DefaultMaxImageBytes,
        int maxPagesPerBatch = DefaultMaxPagesPerBatch)
    {
        if (maxImageBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxImageBytes), "MaxImageBytes must be positive.");
        }

        if (maxPagesPerBatch <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPagesPerBatch), "MaxPagesPerBatch must be positive.");
        }

        MaxImageBytes = maxImageBytes;
        MaxPagesPerBatch = maxPagesPerBatch;
    }

    public int MaxImageBytes { get; }

    public int MaxPagesPerBatch { get; }
}
