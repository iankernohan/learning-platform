using System.Text;
using PersonalLearning.Application.ImageTextExtraction;

namespace PersonalLearning.UnitTests;

public sealed class ImageFileValidatorTests
{
    private static readonly byte[] ValidJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
    private static readonly byte[] ValidPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];
    private static readonly byte[] ValidWebP = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0x24, 0x00, 0x00, 0x00, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];

    private readonly ImageFileValidator _validator = new(new ImageTextExtractionOptions(maxImageBytes: 1024));

    [Fact]
    public void AcceptsValidJpegPngAndWebPMagicBytes()
    {
        var jpeg = _validator.Validate(ValidJpeg, "image/jpeg", "  Biology \n", "\tCells\r");
        var png = _validator.Validate(ValidPng, "IMAGE/PNG; charset=utf-8", null, null);
        var webp = _validator.Validate(ValidWebP, "image/webp", "   ", null);

        Assert.Equal("image/jpeg", jpeg.MimeType);
        Assert.Equal("Biology", jpeg.Subject);
        Assert.Equal("Cells", jpeg.Topic);
        Assert.Equal("image/png", png.MimeType);
        Assert.Equal("image/webp", webp.MimeType);
        Assert.Null(webp.Subject);
    }

    [Fact]
    public void RejectsEmptyPayload()
    {
        var exception = Assert.Throws<InvalidImageFileException>(() =>
            _validator.Validate(ReadOnlySpan<byte>.Empty, "image/png", null, null));

        Assert.Equal(ImageFileValidationError.EmptyFile, exception.Error);
    }

    [Fact]
    public void RejectsPayloadExceedingMaxImageBytes()
    {
        var oversized = new byte[1025];
        ValidPng.CopyTo(oversized, 0);

        var exception = Assert.Throws<InvalidImageFileException>(() =>
            _validator.Validate(oversized, "image/png", null, null));

        Assert.Equal(ImageFileValidationError.FileTooLarge, exception.Error);
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("image/svg+xml")]
    [InlineData("application/pdf")]
    [InlineData("")]
    [InlineData(null)]
    public void RejectsUnsupportedMimeTypes(string? mimeType)
    {
        var exception = Assert.Throws<InvalidImageFileException>(() =>
            _validator.Validate(ValidPng, mimeType, null, null));

        Assert.Equal(ImageFileValidationError.UnsupportedMediaType, exception.Error);
    }

    [Fact]
    public void RejectsSpoofedMimeTypeWhenMagicBytesDoNotMatch()
    {
        var plainText = Encoding.UTF8.GetBytes("<svg onload=alert(1)></svg>");

        var jpegSpoof = Assert.Throws<InvalidImageFileException>(() =>
            _validator.Validate(plainText, "image/jpeg", null, null));
        var pngSpoof = Assert.Throws<InvalidImageFileException>(() =>
            _validator.Validate(ValidJpeg, "image/png", null, null));
        var webpSpoof = Assert.Throws<InvalidImageFileException>(() =>
            _validator.Validate(plainText, "image/webp", null, null));

        Assert.Equal(ImageFileValidationError.InvalidImageSignature, jpegSpoof.Error);
        Assert.Equal(ImageFileValidationError.InvalidImageSignature, pngSpoof.Error);
        Assert.Equal(ImageFileValidationError.InvalidImageSignature, webpSpoof.Error);
    }

    [Fact]
    public void SanitizesHintsByStrippingControlCharsAndBoundingLength()
    {
        var longHint = new string('a', 150) + "\u0007\n";
        var result = _validator.Validate(ValidJpeg, "image/jpeg", longHint, "  Topic\u0000Name  ");

        Assert.Equal(ImageFileValidator.MaxHintLength, result.Subject!.Length);
        Assert.Equal("TopicName", result.Topic);
    }
}
