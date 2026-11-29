using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;

namespace PersonalLearning.UnitTests;

public sealed class OpenAiRetrievalItemGeneratorTests
{
    private const string SourceText = "The complete private source is not sent.";
    private const string ApiKey = "synthetic-test-key";
    private static readonly Guid SourceId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly ApprovedRetrievalConcept[] Concepts =
    [
        new(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "Neural network",
            "A model that learns patterns.",
            null,
            "Neural networks learn patterns."),
        new(
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Backpropagation",
            "An algorithm for adjusting weights.",
            "It uses gradients.",
            "Backpropagation adjusts weights.")
    ];
    private static readonly ApprovedRetrievalConnection[] Connections =
    [
        new(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Concepts[0].Id,
            Concepts[1].Id,
            KnowledgeRelationshipType.Uses,
            "Backpropagation adjusts weights.")
    ];

    [Fact]
    public async Task ProjectsApprovedTextWithFreshAliasesAndMapsResultsBackLocally()
    {
        var handler = new FakeHandler((requestBody, _) => Task.FromResult(JsonResponse(
            ValidResponseFor(requestBody))));
        using var client = new HttpClient(handler);
        var generator = new OpenAiRetrievalItemGenerator(client, ApiKey, Options());

        var result = await generator.GenerateAsync(CreateRequest(), CancellationToken.None);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(new Uri("https://api.openai.com/v1/responses"), handler.RequestUri);
        Assert.Equal("Bearer " + ApiKey, handler.Authorization);
        using var request = JsonDocument.Parse(handler.RequestBody!);
        var root = request.RootElement;
        Assert.Equal(OpenAiRetrievalItemGenerator.Model, root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.Equal(2_048, root.GetProperty("max_output_tokens").GetInt32());
        Assert.True(root.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());
        var systemPrompt = root.GetProperty("input")[0].GetProperty("content").GetString()!;
        Assert.Equal("retrieval-generation-v2", OpenAiRetrievalItemGenerator.PromptVersion);
        Assert.Equal(
            OpenAiRetrievalItemGenerator.PromptVersion,
            systemPrompt.Split('.')[0].Split(' ').Last());
        Assert.Contains("Select Application ONLY when that single concept has a non-null applicationEvidence", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("Select Connection ONLY for a supplied approved relationship", systemPrompt, StringComparison.Ordinal);

        using var projection = JsonDocument.Parse(root.GetProperty("input")[1].GetProperty("content").GetString()!);
        Assert.Equal(2, projection.RootElement.GetProperty("concepts").GetArrayLength());
        Assert.Equal(1, projection.RootElement.GetProperty("relationships").GetArrayLength());
        Assert.Contains("Neural networks learn patterns.", handler.RequestBody, StringComparison.Ordinal);
        Assert.Contains("Backpropagation adjusts weights.", handler.RequestBody, StringComparison.Ordinal);
        Assert.DoesNotContain(SourceId.ToString(), handler.RequestBody, StringComparison.Ordinal);
        Assert.DoesNotContain(SourceText, handler.RequestBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Concepts[0].Id.ToString(), handler.RequestBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Concepts[1].Id.ToString(), handler.RequestBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Connections[0].Id.ToString(), handler.RequestBody, StringComparison.Ordinal);
        Assert.False(projection.RootElement.TryGetProperty("sourceId", out _));
        Assert.False(projection.RootElement.TryGetProperty("originalContent", out _));

        var item = Assert.Single(result.Items);
        Assert.Equal([Concepts[0].Id, Concepts[1].Id], item.ConceptIds);
        Assert.Equal(Connections[0].Id, item.RelationshipId);
    }

    [Fact]
    public async Task RejectsUnknownAliasesWithoutReturningProviderText()
    {
        const string privateProviderText = "private provider response";
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(
            Response(JsonSerializer.Serialize(new
            {
                version = RetrievalItemGenerationVersions.Current,
                items = new[]
                {
                    new
                    {
                        exerciseType = "Recall",
                        conceptAliases = new[] { "unknown-alias" },
                        relationshipAlias = (string?)null
                    }
                }
            })))));
        using var client = new HttpClient(handler);
        var generator = new OpenAiRetrievalItemGenerator(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            generator.GenerateAsync(CreateRequest(), CancellationToken.None));

        Assert.Equal("response_schema_invalid", exception.Code);
        Assert.DoesNotContain(privateProviderText, exception.ToString());
        Assert.DoesNotContain(SourceText, exception.ToString());
    }

    [Fact]
    public async Task EnforcesProjectionByteLimitBeforeSending()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponseFor("{}"))));
        using var client = new HttpClient(handler);
        var generator = new OpenAiRetrievalItemGenerator(
            client,
            ApiKey,
            Options() with { MaxInputBytes = 10 });

        await Assert.ThrowsAsync<RetrievalItemGenerationValidationException>(() =>
            generator.GenerateAsync(CreateRequest(), CancellationToken.None));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task EnforcesRequestAndResponseByteLimits()
    {
        var noCallHandler = new FakeHandler((requestBody, _) => Task.FromResult(JsonResponse(
            ValidResponseFor(requestBody))));
        using var noCallClient = new HttpClient(noCallHandler);
        var requestLimited = new OpenAiRetrievalItemGenerator(
            noCallClient,
            ApiKey,
            Options() with { MaxRequestBytes = 100 });

        await Assert.ThrowsAsync<RetrievalItemGenerationValidationException>(() =>
            requestLimited.GenerateAsync(CreateRequest(), CancellationToken.None));

        Assert.Equal(0, noCallHandler.CallCount);

        var oversizedHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(new string('x', 128))));
        using var oversizedClient = new HttpClient(oversizedHandler);
        var responseLimited = new OpenAiRetrievalItemGenerator(
            oversizedClient,
            ApiKey,
            Options() with { MaxResponseBytes = 32 });

        var exception = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            responseLimited.GenerateAsync(CreateRequest(), CancellationToken.None));

        Assert.Equal("response_limit_exceeded", exception.Code);
    }

    [Fact]
    public async Task RetriesTransientResponsesWithinConfiguredRequestBudget()
    {
        var attempt = 0;
        var handler = new FakeHandler((requestBody, _) => Task.FromResult(
            Interlocked.Increment(ref attempt) == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse(ValidResponseFor(requestBody))));
        using var client = new HttpClient(handler);
        var generator = new OpenAiRetrievalItemGenerator(
            client,
            ApiKey,
            Options() with { MaxRequestsPerProcess = 2, MaxRetries = 1 });

        await generator.GenerateAsync(CreateRequest(), CancellationToken.None);
        Assert.Equal(2, generator.LastAttemptCount);
        var exception = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            generator.GenerateAsync(CreateRequest(), CancellationToken.None));

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("request_budget_exhausted", exception.Code);
        Assert.DoesNotContain(ApiKey, exception.ToString());
        Assert.DoesNotContain(SourceText, exception.ToString());
    }

    [Fact]
    public async Task SanitizesProviderErrors()
    {
        const string privateProviderBody = "private source and synthetic-test-key";
        var handler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(privateProviderBody)
        }));
        using var client = new HttpClient(handler);
        var generator = new OpenAiRetrievalItemGenerator(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            generator.GenerateAsync(CreateRequest(), CancellationToken.None));

        Assert.Equal("provider_request_failed", exception.Code);
        Assert.DoesNotContain(privateProviderBody, exception.ToString());
        Assert.DoesNotContain(ApiKey, exception.ToString());
        Assert.DoesNotContain(SourceText, exception.ToString());
    }

    [Fact]
    public async Task PropagatesCallerCancellation()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse("{}");
        });
        using var client = new HttpClient(handler);
        var generator = new OpenAiRetrievalItemGenerator(client, ApiKey, Options());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            generator.GenerateAsync(CreateRequest(), cancellation.Token));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public void RequiresApprovalAndBoundedConfiguration()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponseFor("{}")))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiRetrievalItemGenerator(client, ApiKey, Options() with { DataTransmissionApproved = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiRetrievalItemGenerator(client, ApiKey, Options() with { ProviderControlsVerified = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiRetrievalItemGenerator(client, ApiKey, Options() with { MaxRetries = 3 }));
    }

    [Fact]
    public async Task UsesDefaultAndCustomValidModelInRequestAndMetadataReader()
    {
        const string customModel = "gpt-6.1-mini_v2";
        const string customSnapshot = "gpt-6.1-mini_v2-2026-11-01";
        var handler = new FakeHandler((requestBody, _) => Task.FromResult(JsonResponse(
            ValidResponseFor(requestBody, model: customSnapshot))));
        using var client = new HttpClient(handler);

        var defaultGenerator = new OpenAiRetrievalItemGenerator(client, ApiKey, Options());
        Assert.Equal(OpenAiRetrievalItemGenerator.Model, defaultGenerator.ConfiguredModel);

        var customGenerator = new OpenAiRetrievalItemGenerator(
            client,
            ApiKey,
            Options() with { Model = customModel });
        Assert.Equal(customModel, customGenerator.ConfiguredModel);

        await customGenerator.GenerateAsync(CreateRequest(), CancellationToken.None);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal(customModel, request.RootElement.GetProperty("model").GetString());
        Assert.Equal(customSnapshot, customGenerator.LastModelSnapshot);

        var mismatchedHandler = new FakeHandler((requestBody, _) => Task.FromResult(JsonResponse(
            ValidResponseFor(requestBody, model: OpenAiRetrievalItemGenerator.Model))));
        using var mismatchedClient = new HttpClient(mismatchedHandler);
        var mismatchedGenerator = new OpenAiRetrievalItemGenerator(
            mismatchedClient,
            ApiKey,
            Options() with { Model = customModel });
        await mismatchedGenerator.GenerateAsync(CreateRequest(), CancellationToken.None);
        Assert.Null(mismatchedGenerator.LastModelSnapshot);

        var maxLengthModel = new string('a', 100);
        var maxLengthGenerator = new OpenAiRetrievalItemGenerator(
            client,
            ApiKey,
            Options() with { Model = maxLengthModel });
        Assert.Equal(maxLengthModel, maxLengthGenerator.ConfiguredModel);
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
            Task.FromResult(JsonResponse(ValidResponseFor("{}")))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiRetrievalItemGenerator(client, ApiKey, Options() with { Model = invalidModel! }));
    }

    [Fact]
    public void RejectsOverlongModelIdentifier()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponseFor("{}")))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiRetrievalItemGenerator(client, ApiKey, Options() with { Model = new string('a', 101) }));
    }

    private static RetrievalItemGenerationRequest CreateRequest() =>
        new(SourceId, SourceText, Concepts, Connections);

    private static OpenAiRetrievalItemGeneratorOptions Options() =>
        new(true, true, 65_536, 2_048, 131_072, 131_072, 10, 1, 5);

    private static string ValidResponseFor(string requestBody, string? model = null)
    {
        using var request = JsonDocument.Parse(requestBody);
        var projectedText = request.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
        using var projection = JsonDocument.Parse(projectedText);
        var concepts = projection.RootElement.GetProperty("concepts");
        var relationship = projection.RootElement.GetProperty("relationships")[0];
        var contract = JsonSerializer.Serialize(new
        {
            version = RetrievalItemGenerationVersions.Current,
            items = new[]
            {
                new
                {
                    exerciseType = "Connection",
                    conceptAliases = new[]
                    {
                        concepts[0].GetProperty("alias").GetString(),
                        concepts[1].GetProperty("alias").GetString()
                    },
                    relationshipAlias = relationship.GetProperty("alias").GetString()
                }
            }
        });
        return Response(contract, model);
    }

    private static string Response(string contract, string? model = null) =>
        JsonSerializer.Serialize(new
        {
            status = "completed",
            model,
            output = new[]
            {
                new
                {
                    content = new[]
                    {
                        new { type = "output_text", text = contract }
                    }
                }
            }
        });

    private static HttpResponseMessage JsonResponse(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        };

    private sealed class FakeHandler(
        Func<string, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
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
            return await send(RequestBody, cancellationToken);
        }
    }
}
