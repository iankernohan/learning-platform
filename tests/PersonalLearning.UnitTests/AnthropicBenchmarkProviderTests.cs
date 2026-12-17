using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;
using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class AnthropicBenchmarkProviderTests
{
    private const string TestApiKey = "synthetic-anthropic-test-key";
    private const string SourceText = "Neural networks learn patterns from examples.";
    private const string Evidence = "Neural networks learn patterns from examples.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void OptionASchemaAdapterDeterministicallyStripsOnlyUnsupportedBoundsAcrossAllWorkflows()
    {
        var extraction = AnthropicKnowledgeProcessor.AdaptedSchema;
        var retrieval = AnthropicRetrievalItemGenerator.AdaptedSchema;
        var evaluation = AnthropicAnswerEvaluator.AdaptedSchema;

        Assert.Equal(18, extraction.StrippedConstraints.Count);
        Assert.Equal(0, retrieval.StrippedConstraints.Count);
        Assert.Equal(2, evaluation.StrippedConstraints.Count);

        // Extraction canonical schema retains its bounds; Retrieval and Evaluation omit length/cardinality bounds for OpenAI strict compatibility.
        Assert.Equal(100, KnowledgeExtractionWorkflowSpec.CanonicalSchema
            .GetProperty("properties").GetProperty("concepts").GetProperty("maxItems").GetInt32());
        Assert.False(RetrievalGenerationWorkflowSpec.CanonicalSchema
            .GetProperty("properties").GetProperty("items").TryGetProperty("maxItems", out _));
        Assert.False(AnswerEvaluationWorkflowSpec.CanonicalSchema
            .GetProperty("properties").GetProperty("misconceptions")
            .GetProperty("items").GetProperty("properties")
            .GetProperty("learnerAnswerQuote").TryGetProperty("minLength", out _));

        // Adapted schemas preserve minItems: 1 where present (extraction), nullability, enums, required, and additionalProperties: false.
        var adaptedConcepts = extraction.Schema.GetProperty("properties").GetProperty("concepts");
        Assert.Equal(1, adaptedConcepts.GetProperty("minItems").GetInt32());
        Assert.False(adaptedConcepts.TryGetProperty("maxItems", out _));
        var explanationType = adaptedConcepts.GetProperty("items").GetProperty("properties")
            .GetProperty("explanation").GetProperty("type").EnumerateArray().Select(v => v.GetString()!).ToArray();
        Assert.Equal(["string", "null"], explanationType);
        Assert.False(adaptedConcepts.GetProperty("items").GetProperty("properties")
            .GetProperty("confidence").TryGetProperty("minimum", out _));

        var adaptedItems = retrieval.Schema.GetProperty("properties").GetProperty("items");
        Assert.False(adaptedItems.TryGetProperty("minItems", out _));
        Assert.False(adaptedItems.TryGetProperty("maxItems", out _));
        Assert.False(adaptedItems.GetProperty("items").GetProperty("properties")
            .GetProperty("conceptAliases").TryGetProperty("minItems", out _));
        Assert.False(adaptedItems.GetProperty("items").GetProperty("properties")
            .GetProperty("conceptAliases").TryGetProperty("maxItems", out _));
        Assert.Equal(
            ["Recall", "Explanation", "Application", "Connection"],
            adaptedItems.GetProperty("items").GetProperty("properties")
                .GetProperty("exerciseType").GetProperty("enum").EnumerateArray().Select(v => v.GetString()!).ToArray());

        var adaptedEvalProps = evaluation.Schema.GetProperty("properties");
        Assert.False(adaptedEvalProps.GetProperty("evidenceUsed").TryGetProperty("minItems", out _));
        Assert.False(adaptedEvalProps.GetProperty("evidenceUsed").TryGetProperty("maxItems", out _));
        Assert.False(adaptedEvalProps.GetProperty("misconceptions").GetProperty("items")
            .GetProperty("properties").GetProperty("learnerAnswerQuote").TryGetProperty("minLength", out _));
        Assert.False(adaptedEvalProps.GetProperty("confidence").TryGetProperty("maximum", out _));
        Assert.False(evaluation.Schema.GetProperty("additionalProperties").GetBoolean());

        AssertStructuralParity(KnowledgeExtractionWorkflowSpec.CanonicalSchema, extraction.Schema);
        AssertStructuralParity(RetrievalGenerationWorkflowSpec.CanonicalSchema, retrieval.Schema);
        AssertStructuralParity(AnswerEvaluationWorkflowSpec.CanonicalSchema, evaluation.Schema);

        // Deterministic repeated adaptation produces identical JSON bytes.
        var secondExtraction = AnthropicBenchmarkSchemaAdapter.Adapt(KnowledgeExtractionWorkflowSpec.CanonicalSchema);
        Assert.Equal(extraction.Schema.GetRawText(), secondExtraction.Schema.GetRawText());
        Assert.Equal(extraction.StrippedConstraints, secondExtraction.StrippedConstraints);
    }

    private static void AssertStructuralParity(JsonElement canonical, JsonElement adapted)
    {
        HashSet<string> strippedKeywords =
        [
            "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum",
            "multipleOf", "minLength", "maxLength", "maxItems"
        ];

        Assert.Equal(canonical.ValueKind, adapted.ValueKind);
        if (canonical.ValueKind == JsonValueKind.Object)
        {
            var expectedProps = canonical.EnumerateObject()
                .Where(p => !strippedKeywords.Contains(p.Name))
                .ToArray();
            var actualProps = adapted.EnumerateObject().ToArray();
            Assert.Equal(expectedProps.Select(p => p.Name), actualProps.Select(p => p.Name));
            for (var i = 0; i < expectedProps.Length; i++)
            {
                AssertStructuralParity(expectedProps[i].Value, actualProps[i].Value);
            }
        }
        else if (canonical.ValueKind == JsonValueKind.Array)
        {
            var expectedItems = canonical.EnumerateArray().ToArray();
            var actualItems = adapted.EnumerateArray().ToArray();
            Assert.Equal(expectedItems.Length, actualItems.Length);
            for (var i = 0; i < expectedItems.Length; i++)
            {
                AssertStructuralParity(expectedItems[i], actualItems[i]);
            }
        }
        else
        {
            Assert.Equal(canonical.GetRawText(), adapted.GetRawText());
        }
    }

    [Fact]
    public void OptionASchemaAdapterStripsUnsupportedMinItemsAndFailsClosedOnUnsupportedFeatures()
    {
        var schemaWithMinItemsTwo = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                items = new { type = "array", minItems = 2, items = new { type = "string" } }
            },
            required = new[] { "items" }
        });

        var adapted = AnthropicBenchmarkSchemaAdapter.Adapt(schemaWithMinItemsTwo);
        Assert.False(adapted.Schema.GetProperty("properties").GetProperty("items").TryGetProperty("minItems", out _));
        var stripped = Assert.Single(adapted.StrippedConstraints);
        Assert.Equal("minItems", stripped.Keyword);

        var schemaWithOneOf = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                value = new { oneOf = new object[] { new { type = "string" }, new { type = "number" } } }
            },
            required = new[] { "value" }
        });
        Assert.Throws<InvalidOperationException>(() => AnthropicBenchmarkSchemaAdapter.Adapt(schemaWithOneOf));

        var schemaWithoutAdditionalPropertiesFalse = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { value = new { type = "string" } },
            required = new[] { "value" }
        });
        Assert.Throws<InvalidOperationException>(() =>
            AnthropicBenchmarkSchemaAdapter.Adapt(schemaWithoutAdditionalPropertiesFalse));

        // Unknown / unlisted keywords fail closed.
        var schemaWithUnknownKeyword = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                items = new { type = "array", prefixItems = new[] { new { type = "string" } } }
            },
            required = new[] { "items" }
        });
        Assert.Throws<InvalidOperationException>(() =>
            AnthropicBenchmarkSchemaAdapter.Adapt(schemaWithUnknownKeyword));

        // Complex enum values fail closed.
        var schemaWithComplexEnum = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                choice = new { @enum = new object[] { new { a = 1 } } }
            },
            required = new[] { "choice" }
        });
        Assert.Throws<InvalidOperationException>(() =>
            AnthropicBenchmarkSchemaAdapter.Adapt(schemaWithComplexEnum));

        // Object in union type array without additionalProperties: false fails closed.
        var schemaWithObjectUnion = JsonSerializer.SerializeToElement(new
        {
            type = new[] { "object", "null" }
        });
        Assert.Throws<InvalidOperationException>(() =>
            AnthropicBenchmarkSchemaAdapter.Adapt(schemaWithObjectUnion));

        // $defs / definitions are recursively adapted and validated.
        var schemaWithDefs = JsonSerializer.SerializeToElement(new
        {
            @defs = new
            {
                node = new
                {
                    type = "object",
                    additionalProperties = false,
                    properties = new { score = new { type = "number", minimum = 0, maximum = 1 } },
                    required = new[] { "score" }
                }
            },
            type = "object",
            additionalProperties = false,
            properties = new { entry = new { @ref = "#/$defs/node" } },
            required = new[] { "entry" }
        });
        var defsRaw = schemaWithDefs.GetRawText().Replace("\"defs\"", "\"$defs\"").Replace("\"ref\"", "\"$ref\"");
        var adaptedDefs = AnthropicBenchmarkSchemaAdapter.Adapt(JsonDocument.Parse(defsRaw).RootElement);
        Assert.Equal(2, adaptedDefs.StrippedConstraints.Count);
        Assert.False(adaptedDefs.Schema.GetProperty("$defs").GetProperty("node").GetProperty("properties")
            .GetProperty("score").TryGetProperty("minimum", out _));
    }

    [Fact]
    public async Task ExtractionAdapterSendsExpectedMessagesPayloadAndSharesPromptAndProjectionWithOpenAi()
    {
        var anthropicHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(ValidExtractionJson(SourceText), thinkingBlock: true))));
        var openAiHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(OpenAiSuccessEnvelope(ValidExtractionJson(SourceText)))));

        using var anthropicClient = new HttpClient(anthropicHandler);
        using var openAiClient = new HttpClient(openAiHandler);
        var anthropicProcessor = new AnthropicKnowledgeProcessor(anthropicClient, TestApiKey, Options());
        var openAiProcessor = new OpenAiKnowledgeProcessor(
            openAiClient,
            TestApiKey,
            new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20));
        var request = new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, "subject", "topic");

        var anthropicResult = await anthropicProcessor.ExtractAsync(request, CancellationToken.None);
        var openAiResult = await openAiProcessor.ExtractAsync(request, CancellationToken.None);
        new KnowledgeExtractionValidator().Validate(anthropicResult, SourceText);

        Assert.Equal(AnthropicBenchmarkTransport.MessagesEndpoint, anthropicHandler.RequestUri);
        Assert.Equal("Bearer " + TestApiKey, anthropicHandler.Authorization);
        Assert.Equal(AnthropicBenchmarkTransport.ApiVersion, anthropicHandler.AnthropicVersion);
        Assert.Equal(BenchmarkModels.ClaudeHaiku55, anthropicProcessor.LastModelSnapshot);
        Assert.Equal(170, anthropicProcessor.LastUsage!.InputTokens);
        Assert.Equal(25, anthropicProcessor.LastUsage.OutputTokens);
        Assert.Equal(openAiResult.Version, anthropicResult.Version);

        using var anthropicDoc = JsonDocument.Parse(anthropicHandler.RequestBody!);
        using var openAiDoc = JsonDocument.Parse(openAiHandler.RequestBody!);
        var anthropicRoot = anthropicDoc.RootElement;
        var openAiRoot = openAiDoc.RootElement;

        Assert.Equal(BenchmarkModels.ClaudeHaiku55, anthropicRoot.GetProperty("model").GetString());
        Assert.Equal(2_048, anthropicRoot.GetProperty("max_tokens").GetInt32());
        Assert.False(anthropicRoot.TryGetProperty("store", out _));
        Assert.False(anthropicRoot.TryGetProperty("temperature", out _));
        Assert.False(anthropicRoot.TryGetProperty("top_p", out _));
        Assert.False(anthropicRoot.TryGetProperty("top_k", out _));
        Assert.False(anthropicRoot.TryGetProperty("thinking", out _));

        // Exact prompt & user projection parity.
        Assert.Equal(
            openAiRoot.GetProperty("input")[0].GetProperty("content").GetString(),
            anthropicRoot.GetProperty("system").GetString());
        Assert.Equal(
            openAiRoot.GetProperty("input")[1].GetProperty("content").GetString(),
            anthropicRoot.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.Equal(
            "json_schema",
            anthropicRoot.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
    }

    [Fact]
    public async Task RetrievalAndEvaluationAdaptersSharePromptsAndProjectionsWithOpenAi()
    {
        var concepts = new ApprovedRetrievalConcept[]
        {
            new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Neural network", "A model.", null, SourceText),
            new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "Weights", "Learned parameters.", null, SourceText)
        };
        var connections = new ApprovedRetrievalConnection[]
        {
            new(Guid.Parse("33333333-3333-3333-3333-333333333333"), concepts[0].Id, concepts[1].Id, KnowledgeRelationshipType.Uses, SourceText)
        };
        var retrievalRequest = new RetrievalItemGenerationRequest(Guid.NewGuid(), SourceText, concepts, connections);

        var retrievalAnthropicHandler = new FakeHandler((body, _) =>
        {
            using var doc = JsonDocument.Parse(body);
            var projection = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            return Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(ValidRetrievalJsonFromProjection(projection))));
        });
        var retrievalOpenAiHandler = new FakeHandler((body, _) =>
        {
            using var doc = JsonDocument.Parse(body);
            var projection = doc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
            return Task.FromResult(JsonResponse(OpenAiSuccessEnvelope(ValidRetrievalJsonFromProjection(projection))));
        });

        using var retrievalAnthropicClient = new HttpClient(retrievalAnthropicHandler);
        using var retrievalOpenAiClient = new HttpClient(retrievalOpenAiHandler);
        var retrievalAnthropic = new AnthropicRetrievalItemGenerator(retrievalAnthropicClient, TestApiKey, Options());
        var retrievalOpenAi = new OpenAiRetrievalItemGenerator(
            retrievalOpenAiClient,
            TestApiKey,
            new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20));

        var retrievalResult = await retrievalAnthropic.GenerateAsync(retrievalRequest, CancellationToken.None);
        await retrievalOpenAi.GenerateAsync(retrievalRequest, CancellationToken.None);
        new RetrievalItemGenerationValidator().Validate(retrievalResult, SourceText, concepts, connections);

        using var retAnthropicDoc = JsonDocument.Parse(retrievalAnthropicHandler.RequestBody!);
        using var retOpenAiDoc = JsonDocument.Parse(retrievalOpenAiHandler.RequestBody!);
        Assert.Equal(
            retOpenAiDoc.RootElement.GetProperty("input")[0].GetProperty("content").GetString(),
            retAnthropicDoc.RootElement.GetProperty("system").GetString());
        Assert.Equal(
            JsonDocument.Parse(retOpenAiDoc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!)
                .RootElement.GetProperty("concepts")[0].GetProperty("name").GetString(),
            JsonDocument.Parse(retAnthropicDoc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!)
                .RootElement.GetProperty("concepts")[0].GetProperty("name").GetString());

        var evalInput = new AnswerEvaluationInput(
            "What is a neural network?",
            "A model that learns patterns.",
            "A neural network is a model that learns patterns.",
            "Award credit for explaining patterns.",
            [Evidence]);
        var evalAnthropicHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(ValidEvaluationJson(Evidence)))));
        var evalOpenAiHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(OpenAiSuccessEnvelope(ValidEvaluationJson(Evidence)))));

        using var evalAnthropicClient = new HttpClient(evalAnthropicHandler);
        using var evalOpenAiClient = new HttpClient(evalOpenAiHandler);
        var evalAnthropic = new AnthropicAnswerEvaluator(evalAnthropicClient, TestApiKey, Options());
        var evalOpenAi = new OpenAiAnswerEvaluator(
            evalOpenAiClient,
            TestApiKey,
            new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20));

        var evalResult = await evalAnthropic.EvaluateAsync(evalInput, CancellationToken.None);
        await evalOpenAi.EvaluateAsync(evalInput, CancellationToken.None);
        new AnswerEvaluationValidator().Validate(evalResult, evalInput, allowFollowUp: true);

        using var evalAnthropicDoc = JsonDocument.Parse(evalAnthropicHandler.RequestBody!);
        using var evalOpenAiDoc = JsonDocument.Parse(evalOpenAiHandler.RequestBody!);
        Assert.Equal(
            evalOpenAiDoc.RootElement.GetProperty("input")[0].GetProperty("content").GetString(),
            evalAnthropicDoc.RootElement.GetProperty("system").GetString());
        Assert.Equal(
            evalOpenAiDoc.RootElement.GetProperty("input")[1].GetProperty("content").GetString(),
            evalAnthropicDoc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());

        await evalAnthropic.EvaluateAsync(evalInput, allowFollowUp: false, CancellationToken.None);
        await evalOpenAi.EvaluateAsync(evalInput, allowFollowUp: false, CancellationToken.None);
        using var singleTurnAnthropicDoc = JsonDocument.Parse(evalAnthropicHandler.RequestBody!);
        using var singleTurnOpenAiDoc = JsonDocument.Parse(evalOpenAiHandler.RequestBody!);
        var anthropicUserContent = singleTurnAnthropicDoc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
        var openAiUserContent = singleTurnOpenAiDoc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
        Assert.Equal(openAiUserContent, anthropicUserContent);
        using var singleTurnContext = JsonDocument.Parse(anthropicUserContent);
        Assert.False(singleTurnContext.RootElement
            .GetProperty("untrusted_evaluation_context")
            .GetProperty("allow_follow_up")
            .GetBoolean());
    }

    [Theory]
    [InlineData(1.5, "Neural network", false)]
    [InlineData(-0.1, "Neural network", false)]
    [InlineData(0.9, "oversized", false)]
    [InlineData(0.9, "Neural network", true)]
    public async Task LocalValidatorRejectsOutOfBoundsExtractionOutputsFromAnthropicEnvelope(
        double confidence,
        string nameSelector,
        bool emptyConcepts)
    {
        var name = nameSelector == "oversized" ? new string('a', 201) : nameSelector;
        var contract = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            emptyConcepts
                ? []
                :
                [
                    new ExtractedConcept("c1", name, "A model.", null, SourceText, confidence, [])
                ],
            []);
        var handler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(contract, JsonOptions)))));
        using var client = new HttpClient(handler);
        var processor = new AnthropicKnowledgeProcessor(client, TestApiKey, Options());

        var extracted = await processor.ExtractAsync(
            new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null),
            CancellationToken.None);

        Assert.Throws<KnowledgeExtractionValidationException>(() =>
            new KnowledgeExtractionValidator().Validate(extracted, SourceText));
    }

    [Fact]
    public async Task LocalValidatorAndAdapterRejectOutOfBoundsRetrievalOutputsFromAnthropicEnvelope()
    {
        var concepts = new ApprovedRetrievalConcept[]
        {
            new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Neural network", "A model.", null, SourceText)
        };
        var request = new RetrievalItemGenerationRequest(Guid.NewGuid(), SourceText, concepts, []);

        // Empty items array and >50 items array rejected at adapter contract boundary.
        var emptyHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(
                JsonSerializer.Serialize(new { version = RetrievalItemGenerationVersions.Current, items = Array.Empty<object>() })))));
        using var emptyClient = new HttpClient(emptyHandler);
        var emptyGen = new AnthropicRetrievalItemGenerator(emptyClient, TestApiKey, Options());
        var emptyEx = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            emptyGen.GenerateAsync(request, CancellationToken.None));
        Assert.Equal("response_schema_invalid", emptyEx.Code);

        var oversizedItemsHandler = new FakeHandler((body, _) =>
        {
            using var doc = JsonDocument.Parse(body);
            var projection = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            using var projDoc = JsonDocument.Parse(projection);
            var alias = projDoc.RootElement.GetProperty("concepts")[0].GetProperty("alias").GetString()!;
            var tooManyItems = Enumerable.Range(0, 51)
                .Select(_ => new { exerciseType = "Recall", conceptAliases = new[] { alias }, relationshipAlias = (string?)null })
                .ToArray();
            return Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(
                JsonSerializer.Serialize(new { version = RetrievalItemGenerationVersions.Current, items = tooManyItems }))));
        });
        using var oversizedItemsClient = new HttpClient(oversizedItemsHandler);
        var oversizedItemsGen = new AnthropicRetrievalItemGenerator(oversizedItemsClient, TestApiKey, Options());
        var oversizedItemsEx = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            oversizedItemsGen.GenerateAsync(request, CancellationToken.None));
        Assert.Equal("response_schema_invalid", oversizedItemsEx.Code);
        Assert.Equal(BenchmarkModels.ClaudeHaiku55, oversizedItemsGen.LastModelSnapshot);
        Assert.Equal(170, oversizedItemsGen.LastUsage!.InputTokens);

        // Empty conceptAliases rejected fail-closed by ParseContract and RetrievalItemGenerationValidator.
        var emptyAliasesHandler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(
                JsonSerializer.Serialize(new
                {
                    version = RetrievalItemGenerationVersions.Current,
                    items = new[]
                    {
                        new { exerciseType = "Recall", conceptAliases = Array.Empty<string>(), relationshipAlias = (string?)null }
                    }
                })))));
        using var emptyAliasesClient = new HttpClient(emptyAliasesHandler);
        var emptyAliasesGen = new AnthropicRetrievalItemGenerator(emptyAliasesClient, TestApiKey, Options());
        var emptyAliasesEx = await Assert.ThrowsAsync<RetrievalItemProviderException>(() =>
            emptyAliasesGen.GenerateAsync(request, CancellationToken.None));
        Assert.Equal("response_schema_invalid", emptyAliasesEx.Code);
        Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            new RetrievalItemGenerationValidator().Validate(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [new GeneratedRetrievalItem("Recall", [], null)]),
                SourceText,
                concepts,
                []));
    }

    [Theory]
    [InlineData(1.2, false, false, false, false)]
    [InlineData(0.9, true, false, false, false)]
    [InlineData(0.9, false, true, false, false)]
    [InlineData(0.9, false, false, true, false)]
    [InlineData(0.9, false, false, false, true)]
    public async Task LocalValidatorRejectsOutOfBoundsEvaluationOutputsFromAnthropicEnvelope(
        double confidence,
        bool oversizedFeedback,
        bool oversizedOmissions,
        bool emptyEvidenceUsed,
        bool emptyMisconceptionQuote)
    {
        var input = new AnswerEvaluationInput(
            "What is a neural network?",
            "A model that learns patterns.",
            "A neural network is a model that learns patterns.",
            "Award credit for explaining patterns.",
            [Evidence]);
        var feedback = oversizedFeedback ? new string('e', 1_001) : Evidence;
        var omissions = oversizedOmissions
            ? Enumerable.Range(0, 6).Select(_ => new AnswerEvaluationFinding("learns", Evidence, null)).ToArray()
            : Array.Empty<AnswerEvaluationFinding>();
        var misconceptions = emptyMisconceptionQuote
            ? [new AnswerEvaluationFinding("learns", Evidence, string.Empty)]
            : Array.Empty<AnswerEvaluationFinding>();
        var evidenceUsed = emptyEvidenceUsed ? Array.Empty<string>() : new[] { feedback };

        var evalResult = new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.Correct,
            omissions,
            misconceptions,
            evidenceUsed,
            feedback,
            SchedulingRating.Good,
            confidence,
            null,
            false,
            AnswerCompleteness.Complete,
            ConceptualUnderstanding.Demonstrated,
            AnswerRelevance.Relevant);

        var handler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(evalResult, JsonOptions)))));
        using var client = new HttpClient(handler);
        var evaluator = new AnthropicAnswerEvaluator(client, TestApiKey, Options());

        var result = await evaluator.EvaluateAsync(input, CancellationToken.None);
        Assert.Throws<InvalidAnswerEvaluationException>(() =>
            new AnswerEvaluationValidator().Validate(result, input, allowFollowUp: true));
    }

    [Theory]
    [InlineData("""{"type":"message","model":"claude-haiku-5-5","stop_reason":"max_tokens","content":[{"type":"text","text":"{}"}],"usage":{"input_tokens":120,"output_tokens":2048}}""", "provider_incomplete", true)]
    [InlineData("""{"type":"message","stop_reason":"end_turn","content":[{"type":"thinking","thinking":"..."}]}""", "response_schema_invalid", false)]
    [InlineData("""{"type":"message","stop_reason":"end_turn","content":[{"type":"text","text":"{"}]}""", "response_schema_invalid", false)]
    [InlineData("""{"type":"message","stop_reason":"end_turn","content":[{"type":"tool_use","id":"1","name":"x","input":{}}]}""", "response_schema_invalid", false)]
    [InlineData("[]", "response_schema_invalid", false)]
    [InlineData("null", "response_schema_invalid", false)]
    [InlineData("\"text\"", "response_schema_invalid", false)]
    [InlineData("123", "response_schema_invalid", false)]
    [InlineData("not json", "response_schema_invalid", false)]
    public async Task RejectsIncompleteAndMalformedAnthropicResponses(string body, string expectedCode, bool expectUsage)
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(body)));
        using var client = new HttpClient(handler);
        var processor = new AnthropicKnowledgeProcessor(client, TestApiKey, Options());

        var ex = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            processor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));

        Assert.Equal(expectedCode, ex.Code);
        if (expectUsage)
        {
            Assert.Equal(BenchmarkModels.ClaudeHaiku55, processor.LastModelSnapshot);
            Assert.Equal(120, processor.LastUsage!.InputTokens);
            Assert.Equal(2048, processor.LastUsage.OutputTokens);
        }
    }

    [Fact]
    public async Task HandlesRefusalsRetriesBoundsTimeoutsAndCancellationWithoutLeakingSecrets()
    {
        const string refusalText = "Sensitive refusal details.";
        var refusalHandler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(JsonSerializer.Serialize(new
        {
            id = "msg_sensitive_id",
            type = "message",
            model = BenchmarkModels.ClaudeHaiku55,
            stop_reason = "refusal",
            stop_details = new { type = "refusal", category = "general_harms", explanation = refusalText },
            content = new[] { new { type = "text", text = refusalText } },
            usage = new { input_tokens = 88, output_tokens = 12 }
        }))));
        using var refusalClient = new HttpClient(refusalHandler);
        var refusalProcessor = new AnthropicKnowledgeProcessor(refusalClient, TestApiKey, Options());

        var refusalEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            refusalProcessor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("provider_refusal", refusalEx.Code);
        Assert.Equal(BenchmarkModels.ClaudeHaiku55, refusalProcessor.LastModelSnapshot);
        Assert.Equal(88, refusalProcessor.LastUsage!.InputTokens);
        Assert.Equal(12, refusalProcessor.LastUsage.OutputTokens);
        Assert.DoesNotContain(refusalText, refusalEx.ToString());
        Assert.DoesNotContain(TestApiKey, refusalEx.ToString());

        // Retries 429 and 529 overloaded, then respects MaxRequestsPerProcess.
        var attempts = 0;
        var retryHandler = new FakeHandler((_, _) =>
        {
            var current = Interlocked.Increment(ref attempts);
            return Task.FromResult(current switch
            {
                1 => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
                2 => new HttpResponseMessage((HttpStatusCode)529),
                _ => JsonResponse(AnthropicSuccessEnvelope(ValidExtractionJson(SourceText)))
            });
        });
        using var retryClient = new HttpClient(retryHandler);
        var retryProcessor = new AnthropicKnowledgeProcessor(
            retryClient,
            TestApiKey,
            Options() with { MaxRetries = 2, MaxRequestsPerProcess = 3 });
        await retryProcessor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None);
        Assert.Equal(3, retryProcessor.LastAttemptCount);
        var budgetEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            retryProcessor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("request_budget_exhausted", budgetEx.Code);

        // Error response body is never leaked.
        const string errorBody = "secret api error body synthetic-anthropic-test-key";
        var errorHandler = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(errorBody)
        }));
        using var errorClient = new HttpClient(errorHandler);
        var errorProcessor = new AnthropicKnowledgeProcessor(errorClient, TestApiKey, Options());
        var requestEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            errorProcessor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("provider_request_failed", requestEx.Code);
        Assert.DoesNotContain(errorBody, requestEx.ToString());

        // Timeout and caller cancellation.
        var hangingHandler = new FakeHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return JsonResponse("{}");
        });
        using var hangingClient = new HttpClient(hangingHandler);
        var timeoutProcessor = new AnthropicKnowledgeProcessor(hangingClient, TestApiKey, Options() with { RequestTimeoutSeconds = 1 });
        var timeoutEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            timeoutProcessor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("provider_timeout", timeoutEx.Code);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            timeoutProcessor.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), cts.Token));

        // Input, request, and response byte bounds.
        var inputLimited = new AnthropicKnowledgeProcessor(errorClient, TestApiKey, Options() with { MaxInputBytes = 4 });
        var inputEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            inputLimited.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("input_limit_exceeded", inputEx.Code);

        var requestLimited = new AnthropicKnowledgeProcessor(errorClient, TestApiKey, Options() with { MaxRequestBytes = 100 });
        var reqLimitEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            requestLimited.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("request_limit_exceeded", reqLimitEx.Code);

        var oversizedHandler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(new string('x', 128))));
        using var oversizedClient = new HttpClient(oversizedHandler);
        var responseLimited = new AnthropicKnowledgeProcessor(oversizedClient, TestApiKey, Options() with { MaxResponseBytes = 32 });
        var respLimitEx = await Assert.ThrowsAsync<KnowledgeProviderException>(() =>
            responseLimited.ExtractAsync(new KnowledgeExtractionRequest(Guid.NewGuid(), SourceText, null, null), CancellationToken.None));
        Assert.Equal("response_limit_exceeded", respLimitEx.Code);

        // Missing approval / credentials fails closed.
        Assert.Throws<InvalidOperationException>(() =>
            new AnthropicKnowledgeProcessor(errorClient, string.Empty, Options()));
        Assert.Throws<InvalidOperationException>(() =>
            new AnthropicKnowledgeProcessor(errorClient, TestApiKey, Options() with { DataTransmissionApproved = false }));
        Assert.Throws<InvalidOperationException>(() =>
            new AnthropicKnowledgeProcessor(errorClient, TestApiKey, Options() with { ProviderControlsVerified = false }));
    }

    [Theory]
    [InlineData(LunaExperimentArm.InstructionsOnly)]
    [InlineData(LunaExperimentArm.InstructionsAndReducedContext)]
    public async Task LunaContextExperimentArmsApplyIdenticallyToAnthropicMessagesPayloads(LunaExperimentArm arm)
    {
        const string retrievalContext = """
            {
              "concepts": [{
                "alias":"c-1", "name":"Feedback loop", "definition":"An output influences a later input.",
                "explanation":"The result changes a subsequent input.", "evidence":"A source quotation.",
                "applicationEvidence":"A thermostat adjusts heating after measuring temperature."
              }],
              "relationships": [{
                "alias":"r-1", "fromConceptAlias":"c-1", "toConceptAlias":"c-2",
                "type":"Uses", "evidence":"The source explicitly describes this relationship."
              }]
            }
            """;

        var openAiBody = await CaptureExperimentBody(
            "retrieval",
            arm,
            JsonSerializer.Serialize(new
            {
                model = BenchmarkModels.Gpt6Luna,
                store = false,
                max_output_tokens = 2048,
                input = new[]
                {
                    new { role = "system", content = "base system" },
                    new { role = "user", content = retrievalContext }
                }
            }));
        var anthropicBody = await CaptureExperimentBody(
            "retrieval",
            arm,
            JsonSerializer.Serialize(new
            {
                model = BenchmarkModels.ClaudeHaiku55,
                max_tokens = 2048,
                system = "base system",
                messages = new[]
                {
                    new { role = "user", content = retrievalContext }
                }
            }));

        using var openAiDoc = JsonDocument.Parse(openAiBody);
        using var anthropicDoc = JsonDocument.Parse(anthropicBody);
        Assert.Equal(
            openAiDoc.RootElement.GetProperty("input")[0].GetProperty("content").GetString(),
            anthropicDoc.RootElement.GetProperty("system").GetString());
        Assert.Equal(
            openAiDoc.RootElement.GetProperty("input")[1].GetProperty("content").GetString(),
            anthropicDoc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Fact]
    public async Task CliSupportsProviderAndModelSelectionPreservesDefaultAndRejectsInvalidCombinations()
    {
        var outWriter = new StringWriter();
        var errWriter = new StringWriter();

        // Default (no --provider / --model) remains openai / gpt-6-luna.
        Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
            ["--mode", "preflight"], outWriter, errWriter, _ => null));
        Assert.Contains("provider=openai model=gpt-6-luna schema_envelope=canonical-strict", outWriter.ToString());

        // Explicit anthropic with default or explicit haiku model across all workflows and arms.
        foreach (var workflow in new[] { "all", "extraction", "retrieval", "evaluation" })
        {
            outWriter = new StringWriter();
            Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
                [
                    "--mode", "preflight",
                    "--provider", "anthropic",
                    "--model", "claude-haiku-5-5",
                    "--benchmark-version", "v2",
                    "--workflow", workflow,
                    "--experiment", LunaContextExperimentHandler.ReducedContextVersion
                ],
                outWriter,
                errWriter,
                _ => null));
            Assert.Contains(
                $"provider=anthropic model=claude-haiku-5-5 schema_envelope={AnthropicBenchmarkSchemaAdapter.EnvelopeMode}",
                outWriter.ToString());
        }

        // Invalid combinations fail clearly with exit code 2.
        string[][] invalidArgs =
        [
            ["--mode", "preflight", "--provider", "unknown"],
            ["--mode", "preflight", "--model", "claude-haiku-5-5"],
            ["--mode", "preflight", "--provider", "openai", "--model", "claude-haiku-5-5"],
            ["--mode", "preflight", "--provider", "anthropic", "--model", "gpt-6-luna"],
            ["--mode", "preflight", "--provider", "anthropic", "--model", "claude-unknown"]
        ];
        foreach (var args in invalidArgs)
        {
            errWriter = new StringWriter();
            Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(args, new StringWriter(), errWriter, _ => null));
            Assert.Contains("benchmark_stopped reason=Invalid", errWriter.ToString());
        }

        // Live mode for anthropic requires ANTHROPIC_API_KEY specifically (not OPENAI_API_KEY).
        errWriter = new StringWriter();
        Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "live-synthetic",
                "--provider", "anthropic",
                "--independent-authorization", "true",
                "--disclosure-verified", "true",
                "--data-transmission-approved", "true",
                "--provider-controls-verified", "true",
                "--confirm-synthetic-only", "true"
            ],
            new StringWriter(),
            errWriter,
            name => name == "OPENAI_API_KEY" ? "should-not-use" : null));
        Assert.Contains("ANTHROPIC_API_KEY", errWriter.ToString());
    }

    [Fact]
    public async Task RunnerExecutesV1AndV2EndToEndWithFakeAnthropicProviderAndSanitizedManifests()
    {
        // V1 run with Anthropic fake handlers.
        var v1Extraction = new V1ExtractionHandler();
        var v1Retrieval = new V1RetrievalHandler();
        var v1Evaluation = new V1EvaluationHandler();
        using var v1ExtClient = new HttpClient(v1Extraction);
        using var v1RetClient = new HttpClient(v1Retrieval);
        using var v1EvalClient = new HttpClient(v1Evaluation);
        var v1Runner = new BenchmarkRunner(
            new AnthropicKnowledgeProcessor(v1ExtClient, TestApiKey, Options()),
            new AnthropicRetrievalItemGenerator(v1RetClient, TestApiKey, Options()),
            new AnthropicAnswerEvaluator(v1EvalClient, TestApiKey, Options()),
            LunaExperimentArm.None,
            BenchmarkProviderSelection.AnthropicHaiku55);

        var v1Report = await v1Runner.RunAsync(CancellationToken.None);
        Assert.True(v1Report.Passed);
        using var v1Log = new StringWriter();
        BenchmarkReportWriter.Write(v1Report, v1Log);
        var v1LogText = v1Log.ToString();
        Assert.DoesNotContain(TestApiKey, v1LogText);
        Assert.DoesNotContain("msg_sensitive_id", v1LogText);
        Assert.Contains("\"providerIdentifier\":\"anthropic\"", v1LogText);
        Assert.Contains("\"modelIdentifier\":\"claude-haiku-5-5\"", v1LogText);
        Assert.Contains("\"modelSnapshots\":[\"claude-haiku-5-5\"]", v1LogText);
        Assert.Contains("\"model_snapshot\":\"claude-haiku-5-5\"", v1LogText);

        // V2 run across all three arms with Anthropic fake handlers.
        foreach (var arm in Enum.GetValues<LunaExperimentArm>())
        {
            var extInner = new V2ExtractionHandler();
            var retInner = new V2RetrievalHandler();
            var evalInner = new V2EvaluationHandler();
            HttpMessageHandler extHandler = arm == LunaExperimentArm.None
                ? extInner : new LunaContextExperimentHandler("extraction", arm, extInner);
            HttpMessageHandler retHandler = arm == LunaExperimentArm.None
                ? retInner : new LunaContextExperimentHandler("retrieval", arm, retInner);
            HttpMessageHandler evalHandler = arm == LunaExperimentArm.None
                ? evalInner : new LunaContextExperimentHandler("evaluation", arm, evalInner);
            using var extClient = new HttpClient(extHandler);
            using var retClient = new HttpClient(retHandler);
            using var evalClient = new HttpClient(evalHandler);

            var v2Runner = new BenchmarkRunner(
                new AnthropicKnowledgeProcessor(extClient, TestApiKey, Options()),
                new AnthropicRetrievalItemGenerator(retClient, TestApiKey, Options()),
                new AnthropicAnswerEvaluator(evalClient, TestApiKey, Options()),
                arm,
                BenchmarkProviderSelection.AnthropicHaiku55);

            var v2Report = await v2Runner.RunV2Async(BenchmarkWorkflowSelection.All, CancellationToken.None);
            Assert.Equal(17, v2Report.Cases.Count);
            using var v2Log = new StringWriter();
            BenchmarkV2ReportWriter.Write(v2Report, v2Log);
            var v2LogText = v2Log.ToString();
            Assert.Contains("\"model_snapshot\":\"claude-haiku-5-5\"", v2LogText);
            Assert.DoesNotContain(TestApiKey, v2LogText);
            Assert.DoesNotContain("msg_sensitive_id", v2LogText);
        }

        // OpenAI production/default model constants remain unchanged.
        Assert.Equal("gpt-6-luna", OpenAiKnowledgeProcessor.Model);
        Assert.Equal("gpt-6-luna", OpenAiRetrievalItemGenerator.Model);
        Assert.Equal("gpt-6-luna", OpenAiAnswerEvaluator.Model);
    }

    private static AnthropicBenchmarkProviderOptions Options() =>
        new(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20);

    private static string ValidExtractionJson(string evidence) =>
        JsonSerializer.Serialize(new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [new ExtractedConcept("c1", "Neural network", "A model.", null, evidence, 0.95, [])],
            []), JsonOptions);

    private static string ValidRetrievalJsonFromProjection(string projectionJson)
    {
        using var doc = JsonDocument.Parse(projectionJson);
        var alias = doc.RootElement.GetProperty("concepts")[0].GetProperty("alias").GetString()!;
        return JsonSerializer.Serialize(new
        {
            version = RetrievalItemGenerationVersions.Current,
            items = new[]
            {
                new { exerciseType = "Recall", conceptAliases = new[] { alias }, relationshipAlias = (string?)null }
            }
        });
    }

    private static string ValidEvaluationJson(string evidence) =>
        JsonSerializer.Serialize(new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.Correct,
            [],
            [],
            [evidence],
            evidence,
            SchedulingRating.Good,
            0.9,
            null,
            false,
            AnswerCompleteness.Complete,
            ConceptualUnderstanding.Demonstrated,
            AnswerRelevance.Relevant), JsonOptions);

    private static string AnthropicSuccessEnvelope(string jsonText, bool thinkingBlock = false)
    {
        var content = thinkingBlock
            ? new object[]
            {
                new { type = "thinking", thinking = "", signature = "sig_test" },
                new { type = "text", text = jsonText }
            }
            : new object[]
            {
                new { type = "text", text = jsonText }
            };
        return JsonSerializer.Serialize(new
        {
            id = "msg_sensitive_id",
            type = "message",
            role = "assistant",
            model = BenchmarkModels.ClaudeHaiku55,
            stop_reason = "end_turn",
            content,
            usage = new
            {
                input_tokens = 150,
                cache_creation_input_tokens = 10,
                cache_read_input_tokens = 10,
                output_tokens = 25
            }
        });
    }

    private static string OpenAiSuccessEnvelope(string jsonText) =>
        JsonSerializer.Serialize(new
        {
            id = "resp_sensitive_id",
            model = "gpt-6-luna-2026-11-18",
            status = "completed",
            output = new[]
            {
                new
                {
                    content = new[]
                    {
                        new { type = "output_text", text = jsonText }
                    }
                }
            }
        });

    private static HttpResponseMessage JsonResponse(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };

    private static async Task<string> CaptureExperimentBody(string workflow, LunaExperimentArm arm, string payload)
    {
        var transport = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var client = new HttpClient(new LunaContextExperimentHandler(workflow, arm, transport));
        using var response = await client.PostAsync(
            "https://example.invalid",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        return transport.RequestBody!;
    }

    private sealed class FakeHandler(
        Func<string, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public string? Authorization { get; private set; }
        public string? AnthropicVersion { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            AnthropicVersion = request.Headers.TryGetValues("anthropic-version", out var values)
                ? values.SingleOrDefault()
                : null;
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return await send(RequestBody, cancellationToken);
        }
    }

    private sealed class V1ExtractionHandler : HttpMessageHandler
    {
        private int _index;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var testCase = SyntheticBenchmarkCases.Extraction[_index++];
            var expected = SyntheticBenchmarkAnswerKey.ForExtraction(testCase.Id);
            var contract = new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                expected.Concepts.Select((concept, index) => new ExtractedConcept(
                    $"concept-{index + 1}",
                    concept.Name,
                    concept.Definition,
                    null,
                    concept.Evidence,
                    0.95,
                    [])).ToArray(),
                expected.Relationships.Select(relationship => new ExtractedRelationship(
                    $"concept-{expected.Concepts.ToList().FindIndex(concept => concept.Name == relationship.FromConceptName) + 1}",
                    $"concept-{expected.Concepts.ToList().FindIndex(concept => concept.Name == relationship.ToConceptName) + 1}",
                    relationship.Type,
                    relationship.Evidence,
                    0.95,
                    [])).ToArray());
            return Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(contract, JsonOptions))));
        }
    }

    private sealed class V1RetrievalHandler : HttpMessageHandler
    {
        private int _index;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var testCase = SyntheticBenchmarkCases.Retrieval[_index++];
            var expectedItems = SyntheticBenchmarkAnswerKey.ForRetrieval(testCase.Id);
            using var doc = JsonDocument.Parse(body);
            var projectionJson = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            using var projection = JsonDocument.Parse(projectionJson);
            var projectedConcepts = projection.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
            var projectedConnections = projection.RootElement.GetProperty("relationships").EnumerateArray().ToArray();
            var items = expectedItems.Select(expected =>
            {
                var aliases = expected.ConceptNames.Select(name => projectedConcepts
                    .Single(concept => concept.GetProperty("name").GetString() == name)
                    .GetProperty("alias").GetString()).ToArray();
                var relationshipAlias = expected.RelationshipFromName is null
                    ? null
                    : projectedConnections.Single(connection =>
                        projectedConcepts.Single(concept =>
                            concept.GetProperty("alias").GetString() ==
                            connection.GetProperty("fromConceptAlias").GetString())
                            .GetProperty("name").GetString() == expected.RelationshipFromName &&
                        projectedConcepts.Single(concept =>
                            concept.GetProperty("alias").GetString() ==
                            connection.GetProperty("toConceptAlias").GetString())
                            .GetProperty("name").GetString() == expected.RelationshipToName)
                        .GetProperty("alias").GetString();
                return new { exerciseType = expected.ExerciseType, conceptAliases = aliases, relationshipAlias };
            }).ToArray();
            return JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(new
            {
                version = RetrievalItemGenerationVersions.Current,
                items
            })));
        }
    }

    private sealed class V1EvaluationHandler : HttpMessageHandler
    {
        private int _index;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var testCase = SyntheticBenchmarkCases.Evaluation[_index++];
            var expected = SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id);
            using var doc = JsonDocument.Parse(body);
            var wrapperJson = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            using var wrapper = JsonDocument.Parse(wrapperJson);
            var evidence = wrapper.RootElement.GetProperty("untrusted_evaluation_context")
                .GetProperty("approved_source_evidence")[0].GetString()!;
            var result = new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                expected.Correctness,
                [],
                [],
                [evidence],
                evidence,
                expected.Correctness == AnswerCorrectness.Incorrect ? SchedulingRating.Again : SchedulingRating.Good,
                0.9,
                null,
                false,
                expected.Kind switch
                {
                    EvaluationAnswerKind.PartiallyCorrect or EvaluationAnswerKind.CorrectPoorExplanation => AnswerCompleteness.Partial,
                    EvaluationAnswerKind.Incorrect or EvaluationAnswerKind.PlausibleMisconception => AnswerCompleteness.Incomplete,
                    _ => AnswerCompleteness.Complete
                },
                expected.Kind switch
                {
                    EvaluationAnswerKind.PartiallyCorrect => ConceptualUnderstanding.Partial,
                    EvaluationAnswerKind.Incorrect or EvaluationAnswerKind.PlausibleMisconception => ConceptualUnderstanding.Misunderstood,
                    EvaluationAnswerKind.CorrectPoorExplanation => ConceptualUnderstanding.NotDemonstrated,
                    _ => ConceptualUnderstanding.Demonstrated
                },
                AnswerRelevance.Relevant);
            return JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(result, JsonOptions)));
        }
    }

    private sealed class V2ExtractionHandler : HttpMessageHandler
    {
        private int _index;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var testCase = SyntheticExtractionBenchmarkV2.Cases[_index++];
            return Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(testCase.Output, JsonOptions))));
        }
    }

    private sealed class V2RetrievalHandler : HttpMessageHandler
    {
        private int _index;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var testCase = RetrievalGenerationBenchmarkV2.Cases[_index++];
            using var doc = JsonDocument.Parse(body);
            var projectionJson = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            using var projection = JsonDocument.Parse(projectionJson);
            var conceptAliases = projection.RootElement.GetProperty("concepts").EnumerateArray()
                .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("alias").GetString()!, StringComparer.Ordinal);
            var relationshipAliases = projection.RootElement.GetProperty("relationships").EnumerateArray()
                .ToDictionary(
                    c => (c.GetProperty("fromConceptAlias").GetString()!, c.GetProperty("toConceptAlias").GetString()!, c.GetProperty("type").GetString()!),
                    c => c.GetProperty("alias").GetString()!);
            var selection = testCase.AcceptedSelections[0];
            var item = new
            {
                exerciseType = selection.ExerciseType,
                conceptAliases = selection.ConceptNames.Select(name => conceptAliases[name]).ToArray(),
                relationshipAlias = selection.RelationshipFromName is null
                    ? null
                    : relationshipAliases[(conceptAliases[selection.RelationshipFromName], conceptAliases[selection.RelationshipToName!], selection.RelationshipType!.Value.ToString())]
            };
            return JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(new
            {
                version = RetrievalItemGenerationVersions.Current,
                items = new[] { item }
            })));
        }
    }

    private sealed class V2EvaluationHandler : HttpMessageHandler
    {
        private int _index;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var testCase = AnswerEvaluationBenchmarkV2.Cases[_index++];
            var expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id);
            var evidence = testCase.Input.ReferenceAnswer;
            var result = new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                expected.Correctness,
                [],
                expected.HasMisconception ? [new AnswerEvaluationFinding("There are 13 seeds in total", evidence, testCase.Input.Answer)] : [],
                [evidence],
                evidence,
                SchedulingRating.Good,
                0.9,
                null,
                false,
                expected.Completeness,
                expected.ConceptualUnderstanding,
                expected.Relevance);
            return Task.FromResult(JsonResponse(AnthropicSuccessEnvelope(JsonSerializer.Serialize(result, JsonOptions))));
        }
    }
}
