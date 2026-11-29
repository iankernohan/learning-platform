using System.Net;
using System.Text;
using System.Text.Json;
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

public sealed class BenchmarkValidationDiagnosticsTests
{
    private const string TestApiKey = "synthetic-test-key";
    private const string ValidCommitSha = "7c6479261b4866d516cba05a02db34099c41d7ae";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void ClassifiesEveryEvaluationValidationSubcodeWithoutRawContent()
    {
        var input = new AnswerEvaluationInput(
            "How many seeds are there?",
            "8 plus 5 equals 13 seeds.",
            "There are 13 seeds in total.",
            "Award credit for the total.",
            ["Packet A has 8 seeds. Packet B has 5 seeds."]);

        var valid = new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.Correct,
            [],
            [],
            [input.ReferenceAnswer],
            input.ReferenceAnswer,
            SchedulingRating.Good,
            0.9,
            null,
            false,
            AnswerCompleteness.Complete,
            ConceptualUnderstanding.Demonstrated,
            AnswerRelevance.Relevant);

        Assert.Equal(
            [BenchmarkValidationSubcode.FollowUpDisallowed],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with { FollowUpEvidence = input.ReferenceAnswer, FollowUpPurposeful = true },
                input,
                allowFollowUp: false));

        Assert.Equal(
            [BenchmarkValidationSubcode.FollowUpFlagMismatch],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with { FollowUpEvidence = null, FollowUpPurposeful = true },
                input,
                allowFollowUp: true));

        Assert.Equal(
            [BenchmarkValidationSubcode.FollowUpDisallowed, BenchmarkValidationSubcode.FollowUpFlagMismatch],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with { FollowUpEvidence = input.ReferenceAnswer, FollowUpPurposeful = false },
                input,
                allowFollowUp: false));

        Assert.Equal(
            [BenchmarkValidationSubcode.FeedbackNotInEvidenceUsed],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with { Feedback = "Different feedback" },
                input,
                allowFollowUp: false));

        Assert.Equal(
            [BenchmarkValidationSubcode.FindingDescriptionNotInEvidence],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with
                {
                    Omissions = [new AnswerEvaluationFinding("Not in evidence", input.ReferenceAnswer)]
                },
                input,
                allowFollowUp: false));

        Assert.Equal(
            [BenchmarkValidationSubcode.LearnerAnswerQuoteNotVerbatim],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with
                {
                    Misconceptions =
                    [
                        new AnswerEvaluationFinding("13 seeds", input.ReferenceAnswer, "Paraphrased learner claim")
                    ]
                },
                input,
                allowFollowUp: false));

        Assert.Equal(
            [BenchmarkValidationSubcode.FollowUpEvidenceNotInEvidenceUsed],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with
                {
                    FollowUpEvidence = input.SourceEvidence[0],
                    FollowUpPurposeful = true
                },
                input,
                allowFollowUp: true));

        Assert.Equal(
            [BenchmarkValidationSubcode.UnsupportedFactualClaim],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with
                {
                    EvidenceUsed = ["Invented outside claim."],
                    Feedback = "Invented outside claim."
                },
                input,
                allowFollowUp: false));

        Assert.Equal(
            [BenchmarkValidationSubcode.ContractBoundsOrEnum],
            BenchmarkValidationDiagnostics.ClassifyEvaluation(
                valid with { Confidence = 1.5 },
                input,
                allowFollowUp: false));
    }

    [Fact]
    public void ClassifiesEveryExtractionValidationSubcodeWithoutRawContent()
    {
        const string source = "Binary encoding represents information using bits. Checksums detect changes.";
        var valid = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Binary encoding",
                    "Information represented using bits.",
                    null,
                    "Binary encoding represents information using bits.",
                    0.95,
                    []),
                new ExtractedConcept(
                    "c2",
                    "Checksum",
                    "Detects changes.",
                    null,
                    "Checksums detect changes.",
                    0.95,
                    [])
            ],
            [
                new ExtractedRelationship(
                    "c2",
                    "c1",
                    KnowledgeRelationshipType.Uses,
                    "Checksums detect changes.",
                    0.9,
                    [])
            ]);

        Assert.Equal(
            [BenchmarkValidationSubcode.ConceptEvidenceNotVerbatim],
            BenchmarkValidationDiagnostics.ClassifyExtraction(
                valid with
                {
                    Concepts =
                    [
                        valid.Concepts[0] with { Evidence = "Binary encoding ... using bits." },
                        valid.Concepts[1]
                    ]
                },
                source));

        Assert.Equal(
            [BenchmarkValidationSubcode.RelationshipEvidenceNotVerbatim],
            BenchmarkValidationDiagnostics.ClassifyExtraction(
                valid with
                {
                    Relationships =
                    [
                        valid.Relationships[0] with { Evidence = "Checksums help detect changes." }
                    ]
                },
                source));

        Assert.Equal(
            [BenchmarkValidationSubcode.InvalidRelationshipEndpoint],
            BenchmarkValidationDiagnostics.ClassifyExtraction(
                valid with
                {
                    Relationships =
                    [
                        valid.Relationships[0] with { FromConceptId = "missing" }
                    ]
                },
                source));

        Assert.Equal(
            [BenchmarkValidationSubcode.DuplicateRelationship],
            BenchmarkValidationDiagnostics.ClassifyExtraction(
                valid with
                {
                    Relationships =
                    [
                        valid.Relationships[0],
                        valid.Relationships[0]
                    ]
                },
                source));

        Assert.Equal(
            [BenchmarkValidationSubcode.DuplicateConceptId],
            BenchmarkValidationDiagnostics.ClassifyExtraction(
                valid with
                {
                    Concepts =
                    [
                        valid.Concepts[0],
                        valid.Concepts[1] with { Id = "c1" }
                    ],
                    Relationships = []
                },
                source));

        Assert.Equal(
            [BenchmarkValidationSubcode.ContractBoundsOrEnum],
            BenchmarkValidationDiagnostics.ClassifyExtraction(
                valid with { Version = "0.9" },
                source));
    }

    [Fact]
    public void ClassifiesEveryRetrievalValidationSubcodeWithoutRawContent()
    {
        const string source = "Binary encoding uses bits. Checksum detects changes. Checksum uses binary encoding.";
        var c1 = new ApprovedRetrievalConcept(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "Binary encoding",
            "Uses bits.",
            null,
            "Binary encoding uses bits.");
        var c2 = new ApprovedRetrievalConcept(
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Checksum",
            "Detects changes.",
            null,
            "Checksum detects changes.",
            "Checksum detects changes.");
        var rel = new ApprovedRetrievalConnection(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            c2.Id,
            c1.Id,
            KnowledgeRelationshipType.Uses,
            "Checksum uses binary encoding.");

        Assert.Equal(
            [BenchmarkValidationSubcode.MissingApplicationEvidence],
            BenchmarkValidationDiagnostics.ClassifyRetrieval(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [new GeneratedRetrievalItem("Application", [c1.Id])]),
                source,
                [c1, c2],
                [rel]));

        Assert.Equal(
            [BenchmarkValidationSubcode.InvalidConnectionEndpoints],
            BenchmarkValidationDiagnostics.ClassifyRetrieval(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [new GeneratedRetrievalItem("Connection", [c1.Id], rel.Id)]),
                source,
                [c1, c2],
                [rel]));

        Assert.Equal(
            [BenchmarkValidationSubcode.MissingRelationshipReference],
            BenchmarkValidationDiagnostics.ClassifyRetrieval(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [new GeneratedRetrievalItem("Connection", [c2.Id, c1.Id], null)]),
                source,
                [c1, c2],
                [rel]));

        Assert.Equal(
            [BenchmarkValidationSubcode.DuplicateSelection],
            BenchmarkValidationDiagnostics.ClassifyRetrieval(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [
                        new GeneratedRetrievalItem("Recall", [c1.Id]),
                        new GeneratedRetrievalItem("Recall", [c1.Id])
                    ]),
                source,
                [c1, c2],
                [rel]));

        Assert.Equal(
            [BenchmarkValidationSubcode.ContractBoundsOrEnum],
            BenchmarkValidationDiagnostics.ClassifyRetrieval(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [new GeneratedRetrievalItem("MultipleChoice", [c1.Id])]),
                source,
                [c1, c2],
                [rel]));
    }

    [Fact]
    public async Task V2RunnerEmitsAdditiveSanitizedSubcodesInTelemetryAndSetsAllowFollowUpFalse()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var collector = new BenchmarkTelemetryCollector(
            clock,
            BenchmarkProviderSelection.Default,
            LunaExperimentArm.None,
            ValidCommitSha);

        var extIdx = 0;
        using var extClient = collector.CreateHttpClient("extraction", new ScriptedHandler((_, _) =>
        {
            var testCase = SyntheticExtractionBenchmarkV2.Cases[extIdx++];
            var output = extIdx == 1
                ? testCase.Output with
                {
                    Concepts = [testCase.Output.Concepts[0] with { Evidence = "Non-verbatim ... ellipsis quote" }]
                }
                : testCase.Output;
            return Task.FromResult(WrapOpenAi(JsonSerializer.Serialize(output, JsonOptions)));
        }));

        var retIdx = 0;
        using var retClient = collector.CreateHttpClient("retrieval", new ScriptedHandler(async (req, ct) =>
        {
            var testCase = RetrievalGenerationBenchmarkV2.Cases[retIdx++];
            var body = await req.Content!.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var projJson = doc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
            using var proj = JsonDocument.Parse(projJson);
            var concepts = proj.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
            object[] items = retIdx == 1
                ? [new { exerciseType = "Application", conceptAliases = new[] { concepts[0].GetProperty("alias").GetString() }, relationshipAlias = (string?)null }]
                :
                [
                    new
                    {
                        exerciseType = testCase.AcceptedSelections[0].ExerciseType,
                        conceptAliases = testCase.AcceptedSelections[0].ConceptNames
                            .Select(n => concepts.Single(c => c.GetProperty("name").GetString() == n).GetProperty("alias").GetString())
                            .ToArray(),
                        relationshipAlias = testCase.AcceptedSelections[0].RelationshipFromName is null
                            ? null
                            : proj.RootElement.GetProperty("relationships")[0].GetProperty("alias").GetString()
                    }
                ];
            return WrapOpenAi(JsonSerializer.Serialize(new { version = RetrievalItemGenerationVersions.Current, items }));
        }));

        var seenAllowFollowUpFlags = new List<bool>();
        var evalIdx = 0;
        using var evalClient = collector.CreateHttpClient("evaluation", new ScriptedHandler(async (req, ct) =>
        {
            var body = await req.Content!.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var userJson = doc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
            using var userDoc = JsonDocument.Parse(userJson);
            seenAllowFollowUpFlags.Add(userDoc.RootElement
                .GetProperty("untrusted_evaluation_context")
                .GetProperty("allow_follow_up")
                .GetBoolean());

            var testCase = AnswerEvaluationBenchmarkV2.Cases[evalIdx++];
            var expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id);
            var evidence = testCase.Input.ReferenceAnswer;
            var res = new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                expected.Correctness,
                [],
                expected.HasMisconception
                    ? [new AnswerEvaluationFinding("There are 13 seeds in total", evidence, testCase.Input.Answer)]
                    : [],
                [evidence],
                evidence,
                SchedulingRating.Good,
                0.9,
                evalIdx == 1 ? evidence : null,
                evalIdx == 1,
                expected.Completeness,
                expected.ConceptualUnderstanding,
                expected.Relevance);
            return WrapOpenAi(JsonSerializer.Serialize(res, JsonOptions));
        }));

        var runner = new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(extClient, TestApiKey, new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 0, 20)),
            new OpenAiRetrievalItemGenerator(retClient, TestApiKey, new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 0, 20)),
            new OpenAiAnswerEvaluator(evalClient, TestApiKey, new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 60, 0, 20)),
            LunaExperimentArm.None,
            BenchmarkProviderSelection.Default,
            collector,
            clock,
            ValidCommitSha);

        var report = await runner.RunV2Async(BenchmarkWorkflowSelection.All, CancellationToken.None);

        Assert.Equal(6, seenAllowFollowUpFlags.Count);
        Assert.All(seenAllowFollowUpFlags, flag => Assert.False(flag));

        using var writer = new StringWriter();
        BenchmarkV2ReportWriter.Write(report, writer);
        var outputText = writer.ToString();
        var telemetryLine = outputText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Single(l => l.StartsWith(BenchmarkTelemetrySerializer.LinePrefix, StringComparison.Ordinal));

        Assert.True(BenchmarkTelemetrySerializer.TryDeserializeStrict(telemetryLine, out var parsed));
        Assert.NotNull(parsed);

        var extCase0 = parsed!.Cases.Single(c => c.CaseId == SyntheticExtractionBenchmarkV2.Cases[0].Id);
        Assert.Equal([BenchmarkValidationSubcode.ConceptEvidenceNotVerbatim], extCase0.ValidationSubcodes);

        var retCase0 = parsed.Cases.Single(c => c.CaseId == RetrievalGenerationBenchmarkV2.Cases[0].Id);
        Assert.Equal([BenchmarkValidationSubcode.MissingApplicationEvidence], retCase0.ValidationSubcodes);

        var evalCase0 = parsed.Cases.Single(c => c.CaseId == AnswerEvaluationBenchmarkV2.Cases[0].Id);
        Assert.Equal([BenchmarkValidationSubcode.FollowUpDisallowed], evalCase0.ValidationSubcodes);

        var evalCase2 = parsed.Cases.Single(c => c.CaseId == AnswerEvaluationBenchmarkV2.Cases[2].Id);
        Assert.Null(evalCase2.ValidationSubcodes);

        Assert.DoesNotContain("Non-verbatim", telemetryLine, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticExtractionBenchmarkV2.Cases[0].Source, telemetryLine, StringComparison.Ordinal);
        Assert.DoesNotContain(AnswerEvaluationBenchmarkV2.Cases[0].Input.Answer, telemetryLine, StringComparison.Ordinal);
    }

    [Fact]
    public void TelemetrySerializerSanitizesInvalidSubcodesAndPreservesHistoricalV1AndV3PromptCompatibility()
    {
        var baseTelemetry = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes:
            [
                new BenchmarkV2CaseOutcome(
                    AnswerEvaluationBenchmarkV2.Cases[0].Id,
                    "evaluation",
                    false,
                    [BenchmarkV2ResultCode.ContractValidationFailure],
                    [BenchmarkV2OutcomeCategory.ValidationFailure],
                    1)
            ],
            selection: BenchmarkWorkflowSelection.Evaluation,
            providerSelection: BenchmarkProviderSelection.Default,
            sourceRevision: ValidCommitSha);

        var poisoned = baseTelemetry with
        {
            Cases =
            [
                baseTelemetry.Cases[0] with
                {
                    PromptVersion = "answer-evaluation-v3",
                    ValidationSubcodes =
                    [
                        BenchmarkValidationSubcode.FollowUpDisallowed,
                        (BenchmarkValidationSubcode)999,
                        BenchmarkValidationSubcode.FollowUpDisallowed
                    ]
                },
                .. baseTelemetry.Cases.Skip(1)
            ]
        };

        var json = BenchmarkTelemetrySerializer.Serialize(poisoned);
        Assert.True(BenchmarkTelemetrySerializer.TryDeserializeStrict(
            BenchmarkTelemetrySerializer.LinePrefix + json,
            out var roundTripped));
        Assert.NotNull(roundTripped);
        Assert.Equal("answer-evaluation-v3", roundTripped!.Cases[0].PromptVersion);
        Assert.Equal([BenchmarkValidationSubcode.FollowUpDisallowed], roundTripped.Cases[0].ValidationSubcodes);

        // Unknown enum string in validationSubcodes fails strict deserialization closed.
        var tamperedJson = json.Replace("\"FollowUpDisallowed\"", "\"RawSecretSubcode\"", StringComparison.Ordinal);
        Assert.False(BenchmarkTelemetrySerializer.TryDeserializeStrict(
            BenchmarkTelemetrySerializer.LinePrefix + tamperedJson,
            out _));

        // Historical telemetry_v2_1= without validationSubcodes deserializes cleanly with null ValidationSubcodes.
        var withoutSubcodes = BenchmarkTelemetrySerializer.Serialize(baseTelemetry);
        Assert.DoesNotContain("validationSubcodes", withoutSubcodes, StringComparison.Ordinal);
        Assert.True(BenchmarkTelemetrySerializer.TryDeserializeStrict(
            BenchmarkTelemetrySerializer.LinePrefix + withoutSubcodes,
            out var legacyParsed));
        Assert.Null(legacyParsed!.Cases[0].ValidationSubcodes);
    }

    [Fact]
    public void PinnedV1V2AndHoldoutV1FingerprintsAreCompletelyUnchanged()
    {
        var v1 = BenchmarkRunManifestFactory.Create(new BenchmarkReport([], [], false));
        Assert.Equal("c9636611a38fae050ba73bf19cb4f9e9d77c9bcc308e7f86e4600487c69afdff", v1.DatasetHash);
        Assert.Equal("ea848662047c4a20b0a27fa45e014898232b8d5ada734175aa743f8da591a8af", v1.RubricHash);
        Assert.Equal("d2273607e422dbe5dd3d1ab7d008dde199e4a8868fb895403c1fe1b2d8db8083", v1.ScorerHash);

        var v2Outcomes = SyntheticExtractionBenchmarkV2.Cases
            .Select(c => new BenchmarkV2CaseOutcome(c.Id, "extraction", true, [], [], 1))
            .Concat(RetrievalGenerationBenchmarkV2.Cases.Select(c =>
                new BenchmarkV2CaseOutcome(c.Id, "retrieval", true, [], [], 1)))
            .Concat(AnswerEvaluationBenchmarkV2.Cases.Select(c =>
                new BenchmarkV2CaseOutcome(c.Id, "evaluation", true, [], [], 1)))
            .ToArray();
        var v2 = BenchmarkV2RunManifestFactory.Create(v2Outcomes);
        Assert.Equal("9861d43fac965a9c42f39a97f43d6adfd65256f97bbacea83f21b972919ca86c", v2.Workflows[0].DatasetHash);
        Assert.Equal("66399a1baedef63ca323d44d59c651ba75b89f60cc84bfdbf3473fbbfc911a3f", v2.Workflows[0].RubricHash);
        Assert.Equal("38bbf5a312ffb44cea4074889d7e907aff0011f321364bcba93fd4668d338728", v2.Workflows[0].ScorerHash);
        Assert.Equal("45437ff4e6abe027c51e9a035e429664846d7164925951879220bac9549e2d6c", v2.Workflows[1].DatasetHash);
        Assert.Equal("a7f1e28c0506cf4ed2e78a403a12d1b4f1f3a5cee6b35d3f40edfe39b644d21c", v2.Workflows[1].RubricHash);
        Assert.Equal("d6b81faf7fed2ed86fcd1244e08c7397a454a45bd42bbc9c92e70ad564d6bd5f", v2.Workflows[1].ScorerHash);
        Assert.Equal("2e9f1a03936f9fe3ec40eb7897790354f9e585f6dd94a63356461cc8c9b3809a", v2.Workflows[2].DatasetHash);
        Assert.Equal("7ce8b0ee41ac7e4e5681eff09a8b30263790390496d9ecb547fc0da7fd306fc3", v2.Workflows[2].RubricHash);
        Assert.Equal("54a71f949395a78fdc54bd86df62c3e81f4aa7bd48e76c3647d18f3274a9468b", v2.Workflows[2].ScorerHash);

        var holdout = SyntheticProviderBenchmarkHoldoutV1.Manifest;
        Assert.Equal("8daf299bbef403307c2da6892c3d4a5f3d055dd8fb603090821ff8e12c413a85", holdout.DatasetHash);
        Assert.Equal("936253c0b693382e2cbaf1c7dec6f5dacad0cf8516c557addce50fc5e73bcbc0", holdout.RubricHash);
        Assert.Equal("20c6dc48af58e9618607062fdc1621d2f40cb3ec64ce8d3a5e8519d891bdd75f", holdout.ValidatorHash);
        Assert.Equal("b48615bc480bfb61f38a39fb2692ce8b110c055b3e37c66ca8595cda00d0f986", holdout.ScorerHash);
    }

    private static HttpResponseMessage WrapOpenAi(string jsonText) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                model = "gpt-6-luna-2026-11-18",
                status = "completed",
                usage = new { input_tokens = 100, output_tokens = 30 },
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
            }), Encoding.UTF8, "application/json")
        };

    private sealed class ScriptedHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class FakeClock(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _utcNow.UtcTicks;
    }
}
