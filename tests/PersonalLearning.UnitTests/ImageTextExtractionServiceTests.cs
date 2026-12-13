using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.ImageTextExtraction;

namespace PersonalLearning.UnitTests;

public sealed class ImageTextExtractionServiceTests
{
    private static readonly byte[] ValidPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01];

    [Fact]
    public async Task EnforcesConsentGateBeforeInvokingExtractor()
    {
        var extractor = new SpyImageTextExtractor();
        var service = CreateService(
            new FakeCurrentUser("user-1"),
            new DenyingConsentGate(),
            extractor);

        await Assert.ThrowsAsync<ProviderConsentRequiredException>(() =>
            service.ExtractAsync(ValidPng, "image/png", "Biology", "Cells", false, CancellationToken.None));

        Assert.False(extractor.WasCalled);
    }

    [Fact]
    public async Task PropagatesUnavailableExceptionWhenExtractorIsUnavailable()
    {
        var service = CreateService(
            new FakeCurrentUser("user-1"),
            new AllowingConsentGate(),
            new UnavailableImageTextExtractor());

        await Assert.ThrowsAsync<ImageTextExtractionUnavailableException>(() =>
            service.ExtractAsync(ValidPng, "image/png", null, null, false, CancellationToken.None));
    }

    [Fact]
    public async Task NormalizesMarkdownAndSanitizesHintsAndWarnings()
    {
        var extractor = new SpyImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult(
                "# Title\r\n\r\n\r\n\r\n• Point one\r\n\t◦ Subpoint [illegible]  ",
                ["  Low contrast\nwarning  ", "", "   "],
                true,
                "gpt-6-luna")
        };
        var service = CreateService(
            new FakeCurrentUser("user-1"),
            new AllowingConsentGate(),
            extractor);

        var result = await service.ExtractAsync(
            ValidPng,
            "image/png",
            "  Biology\u0007 ",
            "\tCell Cycle\r\n",
            true,
            CancellationToken.None);

        Assert.True(extractor.WasCalled);
        Assert.Equal("Biology", extractor.LastRequest!.Subject);
        Assert.Equal("Cell Cycle", extractor.LastRequest.Topic);
        Assert.True(extractor.LastRequest.HighAccuracy);
        Assert.Equal("# Title\n\n- Point one\n  - Subpoint [illegible]", result.ExtractedMarkdown);
        Assert.Equal(["Low contrastwarning"], result.Warnings);
        Assert.True(result.HasIllegibleText);
    }

    [Fact]
    public async Task RejectsMissingCurrentUserSubject()
    {
        var extractor = new SpyImageTextExtractor();
        var service = CreateService(
            new FakeCurrentUser(string.Empty),
            new AllowingConsentGate(),
            extractor);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ExtractAsync(ValidPng, "image/png", null, null, false, CancellationToken.None));

        Assert.False(extractor.WasCalled);
    }

    [Fact]
    public async Task ThrowsValidationExceptionWhenExtractorReturnsInvalidOutput()
    {
        var blankModelExtractor = new SpyImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult("Text", Array.Empty<string>(), false, "   ")
        };
        var nullWarningItemExtractor = new SpyImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult("Text", [null!], false, "gpt-6-luna")
        };
        var oversizedMarkdownExtractor = new SpyImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult(
                new string('x', ImageTextExtractionService.MaxExtractedMarkdownLength + 1),
                Array.Empty<string>(),
                false,
                "gpt-6-luna")
        };

        await Assert.ThrowsAsync<ImageTextExtractionValidationException>(() =>
            CreateService(new FakeCurrentUser("user-1"), new AllowingConsentGate(), blankModelExtractor)
                .ExtractAsync(ValidPng, "image/png", null, null, false, CancellationToken.None));

        await Assert.ThrowsAsync<ImageTextExtractionValidationException>(() =>
            CreateService(new FakeCurrentUser("user-1"), new AllowingConsentGate(), nullWarningItemExtractor)
                .ExtractAsync(ValidPng, "image/png", null, null, false, CancellationToken.None));

        await Assert.ThrowsAsync<ImageTextExtractionValidationException>(() =>
            CreateService(new FakeCurrentUser("user-1"), new AllowingConsentGate(), oversizedMarkdownExtractor)
                .ExtractAsync(ValidPng, "image/png", null, null, false, CancellationToken.None));
    }

    [Fact]
    public async Task CapsWarningsCountAndIndividualWarningLength()
    {
        var warnings = Enumerable.Range(0, ImageTextExtractionService.MaxWarnings + 5)
            .Select(index => $"Warning {index}: " + new string('w', ImageTextExtractionService.MaxWarningLength))
            .ToArray();
        var extractor = new SpyImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult("Text", warnings, false, "gpt-6-luna")
        };

        var result = await CreateService(new FakeCurrentUser("user-1"), new AllowingConsentGate(), extractor)
            .ExtractAsync(ValidPng, "image/png", null, null, false, CancellationToken.None);

        Assert.Equal(ImageTextExtractionService.MaxWarnings, result.Warnings.Count);
        Assert.All(result.Warnings, warning => Assert.True(warning.Length <= ImageTextExtractionService.MaxWarningLength));
    }

    private static ImageTextExtractionService CreateService(
        ICurrentUser currentUser,
        IProviderConsentGate consentGate,
        IImageTextExtractor extractor)
    {
        var options = new ImageTextExtractionOptions();
        return new ImageTextExtractionService(
            currentUser,
            consentGate,
            extractor,
            new ImageFileValidator(options),
            new ImageTextMarkdownNormalizer());
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject => subject;
    }

    private sealed class AllowingConsentGate : IProviderConsentGate
    {
        public Task EnsureGrantedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class DenyingConsentGate : IProviderConsentGate
    {
        public Task EnsureGrantedAsync(CancellationToken cancellationToken) =>
            throw new ProviderConsentRequiredException();
    }

    private sealed class SpyImageTextExtractor : IImageTextExtractor
    {
        public bool WasCalled { get; private set; }

        public ImageTextExtractionRequest? LastRequest { get; private set; }

        public ImageTextExtractionResult NextResult { get; set; } = new(
            "Sample",
            Array.Empty<string>(),
            false,
            "fake-model");

        public Task<ImageTextExtractionResult> ExtractAsync(
            ImageTextExtractionRequest request,
            CancellationToken cancellationToken)
        {
            WasCalled = true;
            LastRequest = request;
            return Task.FromResult(NextResult);
        }
    }
}
