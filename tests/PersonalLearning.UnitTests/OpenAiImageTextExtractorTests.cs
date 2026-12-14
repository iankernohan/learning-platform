using System.Net;
using System.Text;
using System.Text.Json;
using PersonalLearning.Application.ImageTextExtraction;
using PersonalLearning.Infrastructure.ImageTextExtraction;

namespace PersonalLearning.UnitTests;

public sealed class OpenAiImageTextExtractorTests
{
    private const string ApiKey = "synthetic-test-key";
    private static readonly byte[] SamplePng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x11, 0x22, 0x33];

    [Fact]
    public async Task SendsMultimodalResponsesPayloadWithLeanPromptAndStrictSchema()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse(
            "# Notes\n\n- Item A",
            [],
            false,
            model: "gpt-6-luna-2026-12-01",
            inputTokens: 420,
            outputTokens: 85,
            costUsd: 0.0012m))));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options());

        var result = await extractor.ExtractAsync(
            new ImageTextExtractionRequest(SamplePng, "image/png", null, null, HighAccuracy: false),
            CancellationToken.None);

        Assert.Equal("# Notes\n\n- Item A", result.ExtractedMarkdown);
        Assert.Empty(result.Warnings);
        Assert.False(result.HasIllegibleText);
        Assert.Equal("gpt-6-luna-2026-12-01", result.ModelUsed);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, extractor.LastAttemptCount);
        Assert.Equal("gpt-6-luna-2026-12-01", extractor.LastModelSnapshot);
        Assert.NotNull(extractor.LastUsage);
        Assert.Equal(420, extractor.LastUsage!.InputTokens);
        Assert.Equal(85, extractor.LastUsage.OutputTokens);
        Assert.Equal(0.0012m, extractor.LastUsage.CostUsd);

        Assert.Equal(new Uri("https://api.openai.com/v1/responses"), handler.RequestUri);
        Assert.Equal("Bearer " + ApiKey, handler.Authorization);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        var root = request.RootElement;
        Assert.Equal(OpenAiImageTextExtractor.Model, root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.Equal("none", root.GetProperty("reasoning").GetProperty("effort").GetString());
        Assert.Equal(2048, root.GetProperty("max_output_tokens").GetInt32());

        var systemMessage = root.GetProperty("input")[0];
        Assert.Equal("system", systemMessage.GetProperty("role").GetString());
        var systemPrompt = systemMessage.GetProperty("content").GetString()!;
        Assert.StartsWith("Prompt version image-text-extraction-v1.", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("untrusted note data", systemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[illegible]", systemPrompt, StringComparison.Ordinal);
        var wordCount = systemPrompt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        Assert.InRange(wordCount, 80, 220);

        var userMessage = root.GetProperty("input")[1];
        Assert.Equal("user", userMessage.GetProperty("role").GetString());
        var userContent = userMessage.GetProperty("content");
        Assert.Equal(2, userContent.GetArrayLength());

        var textPart = userContent[0];
        Assert.Equal("input_text", textPart.GetProperty("type").GetString());
        var userText = textPart.GetProperty("text").GetString()!;
        Assert.DoesNotContain("Untrusted context hint", userText, StringComparison.Ordinal);

        var imagePart = userContent[1];
        Assert.Equal("input_image", imagePart.GetProperty("type").GetString());
        Assert.Equal($"data:image/png;base64,{Convert.ToBase64String(SamplePng)}", imagePart.GetProperty("image_url").GetString());
        Assert.Equal("high", imagePart.GetProperty("detail").GetString());

        var format = root.GetProperty("text").GetProperty("format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.Equal("image_text_extraction_v1", format.GetProperty("name").GetString());
        Assert.True(format.GetProperty("strict").GetBoolean());
        var schema = format.GetProperty("schema");
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        var properties = schema.GetProperty("properties");
        Assert.True(properties.TryGetProperty("extracted_markdown", out _));
        Assert.True(properties.TryGetProperty("warnings", out _));
        Assert.True(properties.TryGetProperty("has_illegible_text", out _));
        var required = schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()!).ToArray();
        Assert.Equal(["extracted_markdown", "warnings", "has_illegible_text"], required);
    }

    [Fact]
    public async Task UsesHighAccuracyReasoningEffortAndOptionalSubjectTopicHintWhenProvided()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse(
            "- Mitosis [illegible]",
            ["Smudged line near bottom"],
            true))));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(
            client,
            ApiKey,
            Options() with
            {
                DefaultReasoningEffort = "none",
                HighAccuracyReasoningEffort = "medium",
                ImageDetail = "high"
            });

        var result = await extractor.ExtractAsync(
            new ImageTextExtractionRequest(SamplePng, "image/jpeg", " Biology ", " Mitosis ", HighAccuracy: true),
            CancellationToken.None);

        Assert.True(result.HasIllegibleText);
        Assert.Equal(["Smudged line near bottom"], result.Warnings);
        Assert.Equal(OpenAiImageTextExtractor.Model, result.ModelUsed);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        var root = request.RootElement;
        Assert.Equal("medium", root.GetProperty("reasoning").GetProperty("effort").GetString());

        var userContent = root.GetProperty("input")[1].GetProperty("content");
        var userText = userContent[0].GetProperty("text").GetString()!;
        Assert.Contains("Untrusted context hint:", userText, StringComparison.Ordinal);
        Assert.Contains("\"subject\":\"Biology\"", userText, StringComparison.Ordinal);
        Assert.Contains("\"topic\":\"Mitosis\"", userText, StringComparison.Ordinal);

        var imagePart = userContent[1];
        Assert.StartsWith("data:image/jpeg;base64,", imagePart.GetProperty("image_url").GetString(), StringComparison.Ordinal);
        Assert.Equal("high", imagePart.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task RetriesTransientResponsesAndEnforcesProcessRequestBudget()
    {
        var attempts = 0;
        var handler = new FakeHandler((_, _) => Task.FromResult(
            Interlocked.Increment(ref attempts) == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse(ValidResponse("# Recovered", [], false))));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options() with
        {
            MaxRequestsPerProcess = 2,
            MaxRetries = 1
        });

        var result = await extractor.ExtractAsync(
            new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
            CancellationToken.None);

        Assert.Equal("# Recovered", result.ExtractedMarkdown);
        Assert.Equal(2, extractor.LastAttemptCount);

        var exhausted = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("request_budget_exhausted", exhausted.Code);
        Assert.DoesNotContain(ApiKey, exhausted.ToString());
    }

    [Fact]
    public async Task RetriesHttpRequestExceptionAndFailsSanitizedWhenRetriesExhausted()
    {
        var handler = new FakeHandler((_, _) => throw new HttpRequestException("secret-network-detail " + ApiKey));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxRetries = 1 });

        var exception = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("provider_unavailable", exception.Code);
        Assert.DoesNotContain("secret-network-detail", exception.ToString());
        Assert.DoesNotContain(ApiKey, exception.ToString());
    }

    [Fact]
    public async Task PropagatesCallerCancellation()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse(ValidResponse("# Notes", [], false));
        });
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                cancellation.Token));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task ConvertsProviderDeadlineToSanitizedTimeout()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse(ValidResponse("# Notes", [], false));
        });
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options() with { RequestTimeoutSeconds = 1 });

        var exception = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", "PrivateSubject", null, false),
                CancellationToken.None));

        Assert.Equal("provider_timeout", exception.Code);
        Assert.DoesNotContain("PrivateSubject", exception.ToString());
        Assert.DoesNotContain(ApiKey, exception.ToString());
    }

    [Fact]
    public async Task SanitizesNonSuccessResponsesAndStreamFailures()
    {
        const string privateBody = "private extracted note text and synthetic-test-key";
        var errorHandler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(privateBody)
        }));
        using var errorClient = new HttpClient(errorHandler);
        var errorExtractor = new OpenAiImageTextExtractor(errorClient, ApiKey, Options());

        var errorException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            errorExtractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));

        Assert.Equal("provider_request_failed", errorException.Code);
        Assert.DoesNotContain(privateBody, errorException.ToString());
        Assert.DoesNotContain(ApiKey, errorException.ToString());

        var streamHandler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new FailingReadStream(privateBody))
        }));
        using var streamClient = new HttpClient(streamHandler);
        var streamExtractor = new OpenAiImageTextExtractor(streamClient, ApiKey, Options());

        var streamException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            streamExtractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));

        Assert.Equal("provider_unavailable", streamException.Code);
        Assert.DoesNotContain(privateBody, streamException.ToString());
        Assert.DoesNotContain(ApiKey, streamException.ToString());
    }

    [Theory]
    [InlineData("""{"status":"incomplete","output":[]}""", "provider_incomplete")]
    [InlineData("""{"status":"completed","output":[]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{"}]}]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{\"extracted_markdown\":\"ok\",\"warnings\":[],\"has_illegible_text\":false,\"extra\":1}"}]}]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{\"extracted_markdown\":\"ok\",\"warnings\":[]}"}]}]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{\"extracted_markdown\":\"ok\",\"warnings\":[null],\"has_illegible_text\":false}"}]}]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{\"extracted_markdown\":\"a\",\"warnings\":[],\"has_illegible_text\":false}"},{"type":"output_text","text":"{\"extracted_markdown\":\"b\",\"warnings\":[],\"has_illegible_text\":false}"}]}]}""", "response_schema_invalid")]
    public async Task RejectsIncompleteMalformedOrSchemaViolatingResponses(string responseBody, string expectedCode)
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(responseBody)));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));

        Assert.Equal(expectedCode, exception.Code);
    }

    [Fact]
    public async Task RejectsProviderRefusalsWithoutLeakingRefusalText()
    {
        const string refusalText = "Cannot transcribe sensitive private image content.";
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(
            $$"""{"status":"completed","output":[{"content":[{"type":"refusal","refusal":"{{refusalText}}"}]}]}""")));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));

        Assert.Equal("provider_refusal", exception.Code);
        Assert.DoesNotContain(refusalText, exception.ToString());
    }

    [Fact]
    public async Task EnforcesInputMediaTypeRequestAndResponseLimits()
    {
        var noCallHandler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse("# OK", [], false))));
        using var noCallClient = new HttpClient(noCallHandler);

        var extractor = new OpenAiImageTextExtractor(noCallClient, ApiKey, Options());
        var emptyException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(ReadOnlyMemory<byte>.Empty, "image/png", null, null, false),
                CancellationToken.None));
        Assert.Equal("input_empty", emptyException.Code);

        var mimeException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            extractor.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/svg+xml", null, null, false),
                CancellationToken.None));
        Assert.Equal("unsupported_media_type", mimeException.Code);

        var inputLimited = new OpenAiImageTextExtractor(noCallClient, ApiKey, Options() with { MaxInputBytes = 4 });
        var inputException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            inputLimited.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));
        Assert.Equal("input_limit_exceeded", inputException.Code);

        var requestLimited = new OpenAiImageTextExtractor(noCallClient, ApiKey, Options() with { MaxRequestBytes = 100 });
        var requestException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            requestLimited.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));
        Assert.Equal("request_limit_exceeded", requestException.Code);
        Assert.Equal(0, noCallHandler.CallCount);

        var oversizedHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(new string('x', 128))));
        using var oversizedClient = new HttpClient(oversizedHandler);
        var responseLimited = new OpenAiImageTextExtractor(oversizedClient, ApiKey, Options() with { MaxResponseBytes = 32 });
        var responseException = await Assert.ThrowsAsync<ImageTextExtractionProviderException>(() =>
            responseLimited.ExtractAsync(
                new ImageTextExtractionRequest(SamplePng, "image/png", null, null, false),
                CancellationToken.None));
        Assert.Equal("response_limit_exceeded", responseException.Code);
    }

    [Fact]
    public void FailsClosedOnInvalidOptionsAndApprovalFlags()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse("# OK", [], false)))));

        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, "", Options()));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { DataTransmissionApproved = false }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { ProviderControlsVerified = false }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { Model = "bad model!" }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxInputBytes = 0 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxInputBytes = OpenAiImageTextExtractorOptions.MaxSupportedInputBytes + 1 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxOutputTokens = OpenAiImageTextExtractorOptions.MaxSupportedOutputTokens + 1 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxRequestBytes = OpenAiImageTextExtractorOptions.MaxSupportedRequestBytes + 1 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxResponseBytes = OpenAiImageTextExtractorOptions.MaxSupportedResponseBytes + 1 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { MaxRetries = 3 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { RequestTimeoutSeconds = 121 }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { DefaultReasoningEffort = "invalid" }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { HighAccuracyReasoningEffort = "" }));
        Assert.Throws<InvalidOperationException>(() => new OpenAiImageTextExtractor(client, ApiKey, Options() with { ImageDetail = "ultra" }));
    }

    [Fact]
    public async Task SupportsCustomModelAndValidatesModelSnapshotPrefix()
    {
        const string customModel = "gpt-6.1-vision_v2";
        const string customSnapshot = "gpt-6.1-vision_v2-2026-12-01";
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse("# Note", [], false, model: customSnapshot))));
        using var client = new HttpClient(handler);
        var extractor = new OpenAiImageTextExtractor(client, ApiKey, Options() with { Model = customModel });

        var result = await extractor.ExtractAsync(
            new ImageTextExtractionRequest(SamplePng, "image/webp", null, null, false),
            CancellationToken.None);

        Assert.Equal(customModel, extractor.ConfiguredModel);
        Assert.Equal(customSnapshot, extractor.LastModelSnapshot);
        Assert.Equal(customSnapshot, result.ModelUsed);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal(customModel, request.RootElement.GetProperty("model").GetString());
    }

    private static OpenAiImageTextExtractorOptions Options() => new(
        DataTransmissionApproved: true,
        ProviderControlsVerified: true,
        MaxInputBytes: 4_194_304,
        MaxOutputTokens: 2_048,
        MaxRequestBytes: 6_291_456,
        MaxResponseBytes: 262_144,
        MaxRequestsPerProcess: 10,
        MaxRetries: 1,
        RequestTimeoutSeconds: 5);

    private static string ValidResponse(
        string extractedMarkdown,
        string[] warnings,
        bool hasIllegibleText,
        string? model = null,
        int? inputTokens = null,
        int? outputTokens = null,
        decimal? costUsd = null)
    {
        var payloadJson = JsonSerializer.Serialize(new
        {
            extracted_markdown = extractedMarkdown,
            warnings,
            has_illegible_text = hasIllegibleText
        });

        var envelope = new Dictionary<string, object?>
        {
            ["status"] = "completed",
            ["output"] = new[]
            {
                new
                {
                    content = new[]
                    {
                        new
                        {
                            type = "output_text",
                            text = payloadJson
                        }
                    }
                }
            }
        };

        if (model is not null)
        {
            envelope["model"] = model;
        }

        if (inputTokens is not null || outputTokens is not null || costUsd is not null)
        {
            envelope["usage"] = new
            {
                input_tokens = inputTokens,
                output_tokens = outputTokens,
                cost_usd = costUsd
            };
        }

        return JsonSerializer.Serialize(envelope);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class FakeHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        public Uri? RequestUri { get; private set; }

        public string? Authorization { get; private set; }

        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return await responder(request, cancellationToken);
        }
    }

    private sealed class FailingReadStream(string message) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException(message);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException(message));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
