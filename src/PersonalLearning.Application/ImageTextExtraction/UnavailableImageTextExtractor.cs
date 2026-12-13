namespace PersonalLearning.Application.ImageTextExtraction;

public sealed class UnavailableImageTextExtractor : IImageTextExtractor
{
    public Task<ImageTextExtractionResult> ExtractAsync(
        ImageTextExtractionRequest request,
        CancellationToken cancellationToken)
    {
        throw new ImageTextExtractionUnavailableException();
    }
}

public sealed class ImageTextExtractionUnavailableException : Exception
{
    public ImageTextExtractionUnavailableException()
        : base("No image text extractor has been approved and configured.")
    {
    }
}

public sealed class ImageTextExtractionProviderException : Exception
{
    public ImageTextExtractionProviderException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class ImageTextExtractionValidationException : Exception
{
    public ImageTextExtractionValidationException()
        : base("The image text extractor returned an invalid structured response.")
    {
    }
}
