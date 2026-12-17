using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace PersonalLearning.UnitTests;

public sealed class OpenAiAnswerEvaluatorTests
{
    private const string ApiKey = "synthetic-test-key";
    private const string Evidence = "Neural networks learn patterns from examples.";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task ProjectsOnlyApprovedCurrentItemContextAndValidatesGroundedOutput()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse())));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());

        var result = await evaluator.EvaluateAsync(Input(), CancellationToken.None);
        new AnswerEvaluationValidator().Validate(result, Input(), allowFollowUp: true);

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(new Uri("https://api.openai.com/v1/responses"), handler.RequestUri);
        Assert.Equal("Bearer " + ApiKey, handler.Authorization);
        using var request = JsonDocument.Parse(handler.RequestBody!);
        var root = request.RootElement;
        Assert.Equal(OpenAiAnswerEvaluator.Model, root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.Equal(2_048, root.GetProperty("max_output_tokens").GetInt32());
        Assert.True(root.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());
        Assert.Equal("answer-evaluation-v5", OpenAiAnswerEvaluator.PromptVersion);
        Assert.Equal(
            OpenAiAnswerEvaluator.PromptVersion,
            root.GetProperty("input")[0].GetProperty("content").GetString()!
                .Split('.')[0].Split(' ').Last());
        var systemPrompt = root.GetProperty("input")[0].GetProperty("content").GetString()!;
        Assert.Contains("learnerAnswerQuote", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("not evidence that the quoted fact is true", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("When allow_follow_up is false, you MUST return followUpPurposeful: false, followUpEvidence: null, and followUpQuestion: null", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("Do not infer misunderstanding from a short answer", systemPrompt, StringComparison.Ordinal);
        Assert.Contains("exact contiguous substring", systemPrompt, StringComparison.Ordinal);

        var content = root.GetProperty("input")[1].GetProperty("content").GetString();
        using var projectedContext = JsonDocument.Parse(content!);
        var projection = projectedContext.RootElement.GetProperty("untrusted_evaluation_context");
        Assert.Equal(7, projection.EnumerateObject().Count());
        Assert.Equal("What is a neural network?", projection.GetProperty("question").GetString());
        Assert.Equal("A neural network is a model that learns patterns.", projection.GetProperty("reference_answer").GetString());
        Assert.Equal("Award credit for explaining patterns.", projection.GetProperty("evaluation_rubric").GetString());
        Assert.Equal(Evidence, projection.GetProperty("approved_source_evidence")[0].GetString());
        Assert.Equal("A model that learns patterns.", projection.GetProperty("answer").GetString());
        Assert.True(projection.GetProperty("allow_follow_up").GetBoolean());
        Assert.Equal(JsonValueKind.Null, projection.GetProperty("follow_up_context").ValueKind);
        Assert.DoesNotContain("accountId", handler.RequestBody);
        Assert.DoesNotContain("sessionId", handler.RequestBody);
        Assert.DoesNotContain("reviewHistoryId", handler.RequestBody);
    }

    [Fact]
    public async Task ProjectsAllowFollowUpFalseForSingleTurnAndFollowUpEvaluation()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse())));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());

        await evaluator.EvaluateAsync(Input(), allowFollowUp: false, CancellationToken.None);

        using var singleTurnRequest = JsonDocument.Parse(handler.RequestBody!);
        var singleTurnContent = singleTurnRequest.RootElement.GetProperty("input")[1].GetProperty("content").GetString();
        using var singleTurnContext = JsonDocument.Parse(singleTurnContent!);
        var singleTurnProjection = singleTurnContext.RootElement.GetProperty("untrusted_evaluation_context");
        Assert.False(singleTurnProjection.GetProperty("allow_follow_up").GetBoolean());
        Assert.Equal(JsonValueKind.Null, singleTurnProjection.GetProperty("follow_up_context").ValueKind);

        var followUpInput = Input() with
        {
            Answer = "Earlier answer",
            FollowUpQuestion = "Why does that happen?",
            FollowUpAnswer = "Current follow-up answer"
        };
        await evaluator.EvaluateAsync(followUpInput, allowFollowUp: true, CancellationToken.None);

        using var followUpRequest = JsonDocument.Parse(handler.RequestBody!);
        var followUpContent = followUpRequest.RootElement.GetProperty("input")[1].GetProperty("content").GetString();
        using var followUpContext = JsonDocument.Parse(followUpContent!);
        var followUpProjection = followUpContext.RootElement.GetProperty("untrusted_evaluation_context");
        Assert.True(followUpProjection.GetProperty("allow_follow_up").GetBoolean());
        Assert.Equal("Current follow-up answer", followUpProjection.GetProperty("answer").GetString());
    }

    [Fact]
    public async Task IncludesEarlierExchangeOnlyWhenEvaluatingPurposefulFollowUp()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse())));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());
        var input = Input() with
        {
            Answer = "Earlier answer",
            FollowUpQuestion = "Why does that happen?",
            FollowUpAnswer = "Current follow-up answer"
        };

        await evaluator.EvaluateAsync(input, CancellationToken.None);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        var content = request.RootElement.GetProperty("input")[1].GetProperty("content").GetString();
        using var projectedContext = JsonDocument.Parse(content!);
        var projection = projectedContext.RootElement.GetProperty("untrusted_evaluation_context");
        Assert.Equal("Current follow-up answer", projection.GetProperty("answer").GetString());
        Assert.False(projection.GetProperty("allow_follow_up").GetBoolean());
        var followUp = projection.GetProperty("follow_up_context");
        Assert.Equal("Why does that happen?", followUp.GetProperty("question").GetString());
        Assert.Equal("Earlier answer", followUp.GetProperty("previous_answer").GetString());
    }

    [Fact]
    public async Task RetriesTransientResponsesWithinConfiguredBudget()
    {
        var attempts = 0;
        var handler = new FakeHandler((_, _) => Task.FromResult(
            Interlocked.Increment(ref attempts) == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse(ValidResponse())));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options() with
        {
            MaxRequestsPerProcess = 2,
            MaxRetries = 1
        });

        await evaluator.EvaluateAsync(Input(), CancellationToken.None);
        Assert.Equal(2, evaluator.LastAttemptCount);
        var exhausted = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            evaluator.EvaluateAsync(Input(), CancellationToken.None));

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("request_budget_exhausted", exhausted.Code);
        Assert.DoesNotContain(ApiKey, exhausted.ToString());
    }

    [Fact]
    public async Task PropagatesCallerCancellation()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse(ValidResponse());
        });
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            evaluator.EvaluateAsync(Input(), cancellation.Token));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task ConvertsDeadlineToSanitizedFailure()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse(ValidResponse());
        });
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options() with { RequestTimeoutSeconds = 1 });

        var exception = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            evaluator.EvaluateAsync(Input(), CancellationToken.None));

        Assert.Equal("provider_timeout", exception.Code);
        Assert.DoesNotContain(Evidence, exception.ToString());
        Assert.DoesNotContain(ApiKey, exception.ToString());
    }

    [Fact]
    public async Task SanitizesProviderErrorsWithoutExposingErrorBody()
    {
        const string privateProviderBody = "synthetic answer and synthetic-test-key";
        var handler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(privateProviderBody)
        }));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            evaluator.EvaluateAsync(Input(), CancellationToken.None));

        Assert.Equal("provider_request_failed", exception.Code);
        Assert.DoesNotContain(privateProviderBody, exception.ToString());
        Assert.DoesNotContain(Evidence, exception.ToString());
    }

    [Theory]
    [InlineData("""{"status":"incomplete","output":[]}""", "provider_incomplete")]
    [InlineData("""{"status":"completed","output":[]}""", "response_schema_invalid")]
    [InlineData("""{"status":"completed","output":[{"content":[{"type":"output_text","text":"{"}]}]}""", "response_schema_invalid")]
    public async Task RejectsIncompleteOrMalformedProviderResponses(string body, string expected)
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(body)));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());

        var exception = await Record.ExceptionAsync(() =>
            evaluator.EvaluateAsync(Input(), CancellationToken.None));

        Assert.NotNull(exception);
        Assert.Equal(expected, exception is AnswerEvaluationProviderException providerException
            ? providerException.Code
            : exception.GetType().Name);
    }

    [Fact]
    public async Task RejectsProviderRefusalsWithoutReturningRefusalText()
    {
        const string refusal = "Do not evaluate this answer.";
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(
            $$"""{"status":"completed","output":[{"content":[{"type":"refusal","refusal":"{{refusal}}"}]}]}""")));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());

        var exception = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            evaluator.EvaluateAsync(Input(), CancellationToken.None));

        Assert.Equal("provider_refusal", exception.Code);
        Assert.DoesNotContain(refusal, exception.ToString());
    }

    [Fact]
    public async Task RejectsUngroundedEvidenceThroughTheApplicationValidator()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse("invented evidence"))));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());
        var input = Input();
        var result = await evaluator.EvaluateAsync(input, CancellationToken.None);

        Assert.Throws<InvalidAnswerEvaluationException>(() =>
            new AnswerEvaluationValidator().Validate(result, input, allowFollowUp: true));
    }

    [Theory]
    [InlineData("Neural networks learn patterns from examples.", true)]
    [InlineData("Why are neural networks conscious?", false)]
    public async Task FollowUpSelectionMustBeGroundedAndIsRenderedLocally(string selection, bool valid)
    {
        var handler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(followUpEvidence: selection))));
        using var client = new HttpClient(handler);
        var evaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());
        var input = Input();
        var result = await evaluator.EvaluateAsync(input, CancellationToken.None);
        var validator = new AnswerEvaluationValidator();

        if (valid)
        {
            var validated = validator.Validate(result, input, allowFollowUp: true);
            Assert.Equal(
                $"How does this approved evidence relate to your answer: “{Evidence}”?",
                AnswerEvaluationFollowUpFormatter.Format(validated));
        }
        else
        {
            Assert.Throws<InvalidAnswerEvaluationException>(() =>
                validator.Validate(result, input, allowFollowUp: true));
        }

        using var request = JsonDocument.Parse(handler.RequestBody!);
        var properties = request.RootElement.GetProperty("text").GetProperty("format")
            .GetProperty("schema").GetProperty("properties");
        Assert.True(properties.TryGetProperty("followUpEvidence", out _));
        Assert.True(properties.TryGetProperty("followUpQuestion", out _));
        Assert.True(properties.TryGetProperty("completeness", out _));
        Assert.True(properties.TryGetProperty("conceptualUnderstanding", out _));
        Assert.True(properties.TryGetProperty("relevance", out _));
        var omissionQuote = properties.GetProperty("omissions").GetProperty("items")
            .GetProperty("properties").GetProperty("learnerAnswerQuote");
        Assert.Equal(
            new[] { "string", "null" },
            omissionQuote.GetProperty("type").EnumerateArray().Select(value => value.GetString()));
        var misconceptionQuote = properties.GetProperty("misconceptions").GetProperty("items")
            .GetProperty("properties").GetProperty("learnerAnswerQuote");
        Assert.Equal("string", misconceptionQuote.GetProperty("type").GetString());
        Assert.False(misconceptionQuote.TryGetProperty("minLength", out _));
        Assert.False(misconceptionQuote.TryGetProperty("maxLength", out _));
    }

    [Fact]
    public async Task EnforcesInputRequestAndResponseLimits()
    {
        var noCallHandler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(ValidResponse())));
        using var noCallClient = new HttpClient(noCallHandler);
        var inputLimited = new OpenAiAnswerEvaluator(noCallClient, ApiKey, Options() with { MaxInputBytes = 10 });
        var inputException = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            inputLimited.EvaluateAsync(Input(), CancellationToken.None));
        Assert.Equal("input_limit_exceeded", inputException.Code);

        var requestLimited = new OpenAiAnswerEvaluator(noCallClient, ApiKey, Options() with { MaxRequestBytes = 100 });
        var requestException = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            requestLimited.EvaluateAsync(Input(), CancellationToken.None));
        Assert.Equal("request_limit_exceeded", requestException.Code);
        Assert.Equal(0, noCallHandler.CallCount);

        var oversizedHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(new string('x', 128))));
        using var oversizedClient = new HttpClient(oversizedHandler);
        var responseLimited = new OpenAiAnswerEvaluator(
            oversizedClient,
            ApiKey,
            Options() with { MaxResponseBytes = 32 });
        var responseException = await Assert.ThrowsAsync<AnswerEvaluationProviderException>(() =>
            responseLimited.EvaluateAsync(Input(), CancellationToken.None));
        Assert.Equal("response_limit_exceeded", responseException.Code);
    }

    [Fact]
    public void RequiresExplicitApprovalAndBoundedConfiguration()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse()))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiAnswerEvaluator(client, ApiKey, Options() with { DataTransmissionApproved = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiAnswerEvaluator(client, ApiKey, Options() with { ProviderControlsVerified = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiAnswerEvaluator(client, ApiKey, Options() with { MaxRetries = 3 }));
    }

    [Fact]
    public async Task UsesDefaultAndCustomValidModelInRequestAndMetadataReader()
    {
        const string customModel = "gpt-6.1-mini_v2";
        const string customSnapshot = "gpt-6.1-mini_v2-2026-11-01";
        var handler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(model: customSnapshot))));
        using var client = new HttpClient(handler);

        var defaultEvaluator = new OpenAiAnswerEvaluator(client, ApiKey, Options());
        Assert.Equal(OpenAiAnswerEvaluator.Model, defaultEvaluator.ConfiguredModel);

        var customEvaluator = new OpenAiAnswerEvaluator(
            client,
            ApiKey,
            Options() with { Model = customModel });
        Assert.Equal(customModel, customEvaluator.ConfiguredModel);

        await customEvaluator.EvaluateAsync(Input(), CancellationToken.None);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal(customModel, request.RootElement.GetProperty("model").GetString());
        Assert.Equal(customSnapshot, customEvaluator.LastModelSnapshot);

        var mismatchedHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse(model: OpenAiAnswerEvaluator.Model))));
        using var mismatchedClient = new HttpClient(mismatchedHandler);
        var mismatchedEvaluator = new OpenAiAnswerEvaluator(
            mismatchedClient,
            ApiKey,
            Options() with { Model = customModel });
        await mismatchedEvaluator.EvaluateAsync(Input(), CancellationToken.None);
        Assert.Null(mismatchedEvaluator.LastModelSnapshot);

        var maxLengthModel = new string('a', 100);
        var maxLengthEvaluator = new OpenAiAnswerEvaluator(
            client,
            ApiKey,
            Options() with { Model = maxLengthModel });
        Assert.Equal(maxLengthModel, maxLengthEvaluator.ConfiguredModel);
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
            Task.FromResult(JsonResponse(ValidResponse()))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiAnswerEvaluator(client, ApiKey, Options() with { Model = invalidModel! }));
    }

    [Fact]
    public void RejectsOverlongModelIdentifier()
    {
        using var client = new HttpClient(new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(ValidResponse()))));

        Assert.Throws<InvalidOperationException>(() =>
            new OpenAiAnswerEvaluator(client, ApiKey, Options() with { Model = new string('a', 101) }));
    }

    private static AnswerEvaluationInput Input() =>
        new(
            "What is a neural network?",
            "A model that learns patterns.",
            "A neural network is a model that learns patterns.",
            "Award credit for explaining patterns.",
            [Evidence]);

    private static OpenAiAnswerEvaluatorOptions Options() =>
        new(true, true, 32_768, 2_048, 131_072, 131_072, 10, 1, 5);

    private static string ValidResponse(
        string evidence = Evidence,
        string? followUpEvidence = null,
        string? model = null)
    {
        var evaluation = JsonSerializer.Serialize(new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.Correct,
            [],
            [],
            [evidence],
            evidence,
            SchedulingRating.Good,
            0.9,
            followUpEvidence,
            followUpEvidence is not null,
            AnswerCompleteness.Complete,
            ConceptualUnderstanding.Demonstrated,
            AnswerRelevance.Relevant), JsonOptions);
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
                        new { type = "output_text", text = evaluation }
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
}
