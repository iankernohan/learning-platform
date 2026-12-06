using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Infrastructure.Knowledge;

namespace PersonalLearning.UnitTests;

public sealed class OpenAiKnowledgeProcessorTests
{
    private const string SourceText = "Neural networks learn patterns.";
    private const string ApiKey = "synthetic-test-key";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task SendsOnlySourceTextWithStrictSchemaAndValidatesEvidenceLocally()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse(SourceText))));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());
        var sourceId = Guid.NewGuid();

        var extraction = await processor.ExtractAsync(
            new KnowledgeExtractionRequest(
                sourceId,
                SourceText,
                "unapproved-subject",
                "unapproved-topic"),
            CancellationToken.None);
        new KnowledgeExtractionValidator().Validate(extraction, SourceText);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(new Uri("https://api.openai.com/v1/responses"), handler.RequestUri);
        Assert.Equal("Bearer " + ApiKey, handler.Authorization);
        using var request = JsonDocument.Parse(handler.RequestBody!);
        var root = request.RootElement;
        Assert.Equal(OpenAiKnowledgeProcessor.Model, root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.Equal(2048, root.GetProperty("max_output_tokens").GetInt32());
        Assert.Equal("json_schema", root.GetProperty("text").GetProperty("format").GetProperty("type").GetString());
        Assert.True(root.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());
        Assert.Equal("knowledge-extraction-v3", OpenAiKnowledgeProcessor.PromptVersion);
        var systemPrompt = root.GetProperty("input")[0].GetProperty("content").GetString()!;
        Assert.Equal(
            OpenAiKnowledgeProcessor.PromptVersion,
            systemPrompt.Split('.')[0].Split(' ').Last());
        Assert.Contains("verbatim contiguous substring", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("no ellipses, edits, combining non-adjacent sentences, or paraphrasing", systemPrompt, StringComparison.Ordinal);

        Assert.Equal("knowledge_extraction_v3", root.GetProperty("text").GetProperty("format").GetProperty("name").GetString());
        var schema = root.GetProperty("text").GetProperty("format").GetProperty("schema");
        var properties = schema.GetProperty("properties");
        Assert.True(properties.TryGetProperty("suggestedSubject", out _));
        Assert.True(properties.TryGetProperty("suggestedTopic", out _));
        Assert.True(properties.TryGetProperty("suggestedTags", out _));
        var required = schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToArray();
        Assert.Contains("suggestedSubject", required);
        Assert.Contains("suggestedTopic", required);
        Assert.Contains("suggestedTags", required);

        var userContent = root.GetProperty("input")[1].GetProperty("content").GetString();
        using var projectedSource = JsonDocument.Parse(userContent!);
        Assert.Equal(SourceText, projectedSource.RootElement.GetProperty("untrusted_source_text").GetString());
        Assert.DoesNotContain(sourceId.ToString(), handler.RequestBody);
        Assert.DoesNotContain("unapproved-subject", handler.RequestBody);
        Assert.DoesNotContain("unapproved-topic", handler.RequestBody);
        Assert.DoesNotContain("sourceId", handler.RequestBody);
    }

    [Fact]
    public async Task DeserializesPopulatedAndNullSuggestedMetadataInV3Response()
    {
        var populatedContract = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "network",
                    "Neural network",
                    "A model that learns patterns.",
                    null,
                    SourceText,
                    0.96,
                    [])
            ],
            [],
            "Computer Science",
            "Neural Networks",
            ["ml", "ai"]);
        var nullContract = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            populatedContract.Concepts,
            [],
            null,
            null,
            null);

        var responses = new Queue<string>([
            JsonSerializer.Serialize(new
            {
                status = "completed",
                output = new[]
                {
                    new
                    {
                        content = new[]
                        {
                            new
                            {
                                type = "output_text",
                                text = JsonSerializer.Serialize(populatedContract, JsonOptions)
                            }
                        }
                    }
                }
            }),
            JsonSerializer.Serialize(new
            {
                status = "completed",
                output = new[]
                {
                    new
                    {
                        content = new[]
                        {
                            new
                            {
                                type = "output_text",
                                text = JsonSerializer.Serialize(nullContract, JsonOptions)
                            }
                        }
                    }
                }
            })
        ]);

        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(responses.Dequeue())));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());

        var populated = await processor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);
        Assert.Equal("Computer Science", populated.SuggestedSubject);
        Assert.Equal("Neural Networks", populated.SuggestedTopic);
        Assert.Equal(["ml", "ai"], populated.SuggestedTags);

        var empty = await processor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);
        Assert.Null(empty.SuggestedSubject);
        Assert.Null(empty.SuggestedTopic);
        Assert.Null(empty.SuggestedTags);
    }

    [Fact]
    public async Task RejectsEvidenceThatIsNotPresentInOriginalSource()
    {
        var handler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse("invented evidence"))));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());

        var extraction = await processor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);

        Assert.Throws<KnowledgeExtractionValidationException>(
            () => new KnowledgeExtractionValidator().Validate(extraction, SourceText));
    }

    [Fact]
    public async Task RetriesTransientResponsesWithinConfiguredRequestBudget()
    {
        var attempts = 0;
        var handler = new FakeHandler((_, _) => Task.FromResult(
            Interlocked.Increment(ref attempts) == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse(ValidResponse(SourceText))));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options() with
        {
            MaxRequestsPerProcess = 2,
            MaxRetries = 1
        });

        await processor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);
        Assert.Equal(2, processor.LastAttemptCount);
        var exhausted = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("request_budget_exhausted", exhausted.Code);
        Assert.DoesNotContain(SourceText, exhausted.Message);
        Assert.DoesNotContain(ApiKey, exhausted.Message);
    }

    [Fact]
    public async Task PropagatesCallerCancellationWithoutExposingRequestContent()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse(ValidResponse(SourceText));
        });
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                cancellation.Token));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task SanitizesProviderErrorsWithoutExposingErrorBody()
    {
        const string privateProviderBody = "user note and synthetic-test-key";
        var handler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(privateProviderBody)
        }));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("provider_request_failed", exception.Code);
        Assert.DoesNotContain(privateProviderBody, exception.ToString());
        Assert.DoesNotContain(SourceText, exception.ToString());
    }

    [Fact]
    public async Task SanitizesResponseStreamFailures()
    {
        const string privateFailure = "private source and synthetic-test-key";
        var handler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new FailingReadStream(privateFailure))
        }));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("provider_unavailable", exception.Code);
        Assert.DoesNotContain(privateFailure, exception.ToString());
        Assert.DoesNotContain(SourceText, exception.ToString());
        Assert.DoesNotContain(ApiKey, exception.ToString());
    }

    [Theory]
    [InlineData("""{"status":"incomplete","output":[]}""", "provider_incomplete")]
    [InlineData("""{"status":"completed","output":[]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{"}]}]}""", "response_schema_invalid")]
    public async Task RejectsIncompleteOrMalformedProviderResponses(string responseBody, string expected)
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(responseBody)));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());

        var exception = await Record.ExceptionAsync(() => processor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None));

        Assert.NotNull(exception);
        Assert.Equal(expected, exception is KnowledgeProviderException providerException
            ? providerException.Code
            : exception.GetType().Name);
    }

    [Fact]
    public async Task RejectsProviderRefusalsWithoutReturningRefusalText()
    {
        const string refusal = "Do not process this source text.";
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(
            $$"""{"status":"completed","output":[{"content":[{"type":"refusal","refusal":"{{refusal}}"}]}]}""")));
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("provider_refusal", exception.Code);
        Assert.DoesNotContain(refusal, exception.ToString());
    }

    [Fact]
    public async Task EnforcesInputAndResponseByteLimits()
    {
        var noCallHandler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse(SourceText))));
        using var noCallClient = new HttpClient(noCallHandler);
        var inputLimited = new OpenAiKnowledgeProcessor(noCallClient, ApiKey, Options() with { MaxInputBytes = 4 });

        var inputException = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            inputLimited.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("input_limit_exceeded", inputException.Code);
        Assert.Equal(0, noCallHandler.CallCount);

        var requestLimited = new OpenAiKnowledgeProcessor(noCallClient, ApiKey, Options() with { MaxRequestBytes = 100 });
        var requestException = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            requestLimited.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("request_limit_exceeded", requestException.Code);
        Assert.Equal(0, noCallHandler.CallCount);

        var oversizedHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(new string('x', 128))));
        using var oversizedClient = new HttpClient(oversizedHandler);
        var responseLimited = new OpenAiKnowledgeProcessor(
            oversizedClient,
            ApiKey,
            Options() with { MaxResponseBytes = 32 });

        var responseException = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            responseLimited.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("response_limit_exceeded", responseException.Code);
    }

    [Fact]
    public async Task ConvertsProviderDeadlineToSanitizedFailure()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse(ValidResponse(SourceText));
        });
        using var client = new HttpClient(handler);
        var processor = new OpenAiKnowledgeProcessor(client, ApiKey, Options() with { RequestTimeoutSeconds = 1 });

        var exception = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
                CancellationToken.None));

        Assert.Equal("provider_timeout", exception.Code);
        Assert.DoesNotContain(SourceText, exception.ToString());
        Assert.DoesNotContain(ApiKey, exception.ToString());
    }

    [Fact]
    public void RequiresExplicitApprovalAndBoundedConfiguration()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(SourceText)))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiKnowledgeProcessor(client, ApiKey, Options() with { DataTransmissionApproved = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiKnowledgeProcessor(client, ApiKey, Options() with { ProviderControlsVerified = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiKnowledgeProcessor(client, ApiKey, Options() with { MaxRetries = 3 }));
    }

    [Fact]
    public async Task UsesDefaultAndCustomValidModelInRequestAndMetadataReader()
    {
        const string customModel = "gpt-6.1-mini_v2";
        const string customSnapshot = "gpt-6.1-mini_v2-2026-11-01";
        var responseBody = ValidResponse(SourceText, model: customSnapshot);
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(responseBody)));
        using var client = new HttpClient(handler);

        var defaultProcessor = new OpenAiKnowledgeProcessor(client, ApiKey, Options());
        Assert.Equal(OpenAiKnowledgeProcessor.Model, defaultProcessor.ConfiguredModel);

        var customProcessor = new OpenAiKnowledgeProcessor(
            client,
            ApiKey,
            Options() with { Model = customModel });
        Assert.Equal(customModel, customProcessor.ConfiguredModel);

        await customProcessor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal(customModel, request.RootElement.GetProperty("model").GetString());
        Assert.Equal(customSnapshot, customProcessor.LastModelSnapshot);

        var mismatchedResponseHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(SourceText, model: OpenAiKnowledgeProcessor.Model))));
        using var mismatchedClient = new HttpClient(mismatchedResponseHandler);
        var mismatchedProcessor = new OpenAiKnowledgeProcessor(
            mismatchedClient,
            ApiKey,
            Options() with { Model = customModel });
        await mismatchedProcessor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);
        Assert.Null(mismatchedProcessor.LastModelSnapshot);

        var maxLengthModel = new string('a', 100);
        var maxLengthProcessor = new OpenAiKnowledgeProcessor(
            client,
            ApiKey,
            Options() with { Model = maxLengthModel });
        Assert.Equal(maxLengthModel, maxLengthProcessor.ConfiguredModel);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("gpt-6 luna")]
    [InlineData("gpt-6\nluna")]
    [InlineData("gpt-6\tluna")]
    [InlineData("gpt-6/luna")]
    [InlineData("gpt-6:luna")]
    [InlineData("gpt-6é")]
    public void RejectsInvalidOrUnsafeModelIdentifiers(string? invalidModel)
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(SourceText)))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiKnowledgeProcessor(client, ApiKey, Options() with { Model = invalidModel! }));
    }

    [Fact]
    public void RejectsOverlongModelIdentifier()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(SourceText)))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiKnowledgeProcessor(client, ApiKey, Options() with { Model = new string('a', 101) }));
    }

    private static OpenAiKnowledgeProcessorOptions Options() =>
        new(true, true, 32_768, 2_048, 131_072, 131_072, 10, 1, 5);

    private static KnowledgeExtractionContract ValidExtraction(string evidence) =>
        new(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "network",
                    "Neural network",
                    "A model that learns patterns.",
                    null,
                    evidence,
                    0.96,
                    [])
            ],
            []);

    private static string ValidResponse(string evidence, string? model = null)
    {
        var extraction = JsonSerializer.Serialize(ValidExtraction(evidence), JsonOptions);
        return JsonSerializer.Serialize(new
        {
            status = "completed",
            model,
            output = new[]
            {
                new
                {
                    content = new[]
                    {
                        new { type = "output_text", text = extraction }
                    }
                }
            }
        });
    }

    private static HttpResponseMessage JsonResponse(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        };

    private sealed class FakeHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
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
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return await send(request, cancellationToken);
        }
    }

    private sealed class FailingReadStream(string message) : MemoryStream
    {
        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException(message));
    }
}
