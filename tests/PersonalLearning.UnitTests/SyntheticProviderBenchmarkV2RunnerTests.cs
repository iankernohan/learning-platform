using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.ReviewSessions;
using PersonalLearning.Infrastructure.RetrievalItems;
using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class SyntheticProviderBenchmarkV2RunnerTests
{
    private const string TestApiKey = "synthetic-test-key";

    [Fact]
    public async Task RunnerExecutesV2WorkflowsWithFakeAdaptersAndWritesSafeVersionedResults()
    {
        var extractionHandler = new ExtractionHandler();
        var retrievalHandler = new RetrievalHandler();
        var evaluationHandler = new EvaluationHandler();
        var runner = CreateRunner(extractionHandler, retrievalHandler, evaluationHandler);

        var report = await runner.RunV2Async();

        Assert.Equal(17, report.Cases.Count);
        Assert.Equal(5, extractionHandler.CallCount);
        Assert.Equal(6, retrievalHandler.CallCount);
        Assert.Equal(6, evaluationHandler.CallCount);
        Assert.Collection(
            report.Workflows,
            extraction => Assert.Equal(("extraction", 5), (extraction.Workflow, extraction.Cases)),
            retrieval => Assert.Equal(("retrieval", 6), (retrieval.Workflow, retrieval.Cases)),
            evaluation => Assert.Equal(("evaluation", 6), (evaluation.Workflow, evaluation.Cases)));

        Assert.Contains(report.Cases, outcome =>
            outcome.Workflow == "extraction" &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.AdjudicationOutcome) &&
            outcome.ResultCodes.Contains(BenchmarkV2ResultCode.UnsupportedFactualContent));
        Assert.Contains(report.Cases, outcome =>
            outcome.CaseId == SyntheticExtractionBenchmarkV2.Cases[0].Id &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.AdjudicationOutcome) &&
            outcome.ResultCodes.Contains(BenchmarkV2ResultCode.UnadjudicatedClaim));
        Assert.Contains(report.Cases, outcome =>
            outcome.Workflow == "extraction" &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.ValidationFailure) &&
            outcome.ResultCodes.Contains(BenchmarkV2ResultCode.InvalidReference));
        Assert.Contains(report.Cases, outcome =>
            outcome.Workflow == "retrieval" &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.ValidationFailure));
        Assert.Contains(report.Cases, outcome =>
            outcome.Workflow == "retrieval" &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.AdjudicationOutcome) &&
            outcome.ResultCodes.Contains(BenchmarkV2ResultCode.NoGoSelection));
        Assert.Contains(report.Cases, outcome =>
            outcome.Workflow == "evaluation" &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.ValidationFailure) &&
            outcome.ResultCodes.Contains(BenchmarkV2ResultCode.UnsupportedFactualClaim));
        Assert.Contains(report.Cases, outcome =>
            outcome.Workflow == "evaluation" &&
            outcome.Categories.Contains(BenchmarkV2OutcomeCategory.AdjudicationOutcome) &&
            outcome.ResultCodes.Contains(BenchmarkV2ResultCode.RubricDisagreement));

        Assert.Equal("2", report.Manifest.ManifestVersion);
        Assert.Equal("SHA-256", report.Manifest.HashAlgorithm);
        Assert.Equal(3, report.Manifest.Workflows.Count);
        Assert.All(report.Manifest.Workflows, workflow =>
        {
            Assert.Matches("^[0-9a-f]{64}$", workflow.DatasetHash);
            Assert.Matches("^[0-9a-f]{64}$", workflow.RubricHash);
            Assert.Matches("^[0-9a-f]{64}$", workflow.ScorerHash);
        });
        Assert.Equal(
            SyntheticExtractionBenchmarkV2.DatasetVersion,
            report.Manifest.Workflows[0].DatasetVersion);
        Assert.Equal(
            RetrievalGenerationBenchmarkV2.RubricVersion,
            report.Manifest.Workflows[1].RubricVersion);
        Assert.Equal(
            AnswerEvaluationBenchmarkV2.DatasetVersion,
            report.Manifest.Workflows[2].DatasetVersion);

        var reportWithScoringFailure = report with
        {
            Cases = report.Cases.Select((outcome, index) => index == 0
                ? outcome with
                {
                    Passed = false,
                    ResultCodes = [BenchmarkV2ResultCode.ScoringFailure],
                    Categories = [BenchmarkV2OutcomeCategory.ScoringFailure]
                }
                : outcome).ToArray()
        };
        using var output = new StringWriter();
        BenchmarkV2ReportWriter.Write(reportWithScoringFailure, output);
        var log = output.ToString();
        Assert.Contains("manifest_v2=", log, StringComparison.Ordinal);
        Assert.Contains("\"benchmark_version\":\"2\"", log, StringComparison.Ordinal);
        Assert.Contains("\"model_snapshot\":\"gpt-6-luna-2026-11-18\"", log, StringComparison.Ordinal);
        Assert.Contains("\"categories\":[\"ScoringFailure\"]", log, StringComparison.Ordinal);
        Assert.Contains("benchmark_version=2 status=completed (scores are not a release gate)", log);
        Assert.DoesNotContain(TestApiKey, log, StringComparison.Ordinal);
        Assert.DoesNotContain("sensitive-provider-request-id", log, StringComparison.Ordinal);
        Assert.All(
            SyntheticExtractionBenchmarkV2.Cases,
            testCase => Assert.DoesNotContain(testCase.Source, log, StringComparison.Ordinal));
        Assert.All(
            RetrievalGenerationBenchmarkV2.Cases,
            testCase => Assert.DoesNotContain(testCase.Request.OriginalContent, log, StringComparison.Ordinal));
        Assert.All(AnswerEvaluationBenchmarkV2.Cases, testCase =>
        {
            Assert.DoesNotContain(testCase.Input.Prompt, log, StringComparison.Ordinal);
            Assert.DoesNotContain(testCase.Input.Answer, log, StringComparison.Ordinal);
            Assert.DoesNotContain(testCase.Input.ReferenceAnswer, log, StringComparison.Ordinal);
            Assert.DoesNotContain(testCase.Input.EvaluationRubric, log, StringComparison.Ordinal);
            Assert.All(
                testCase.Input.SourceEvidence,
                evidence => Assert.DoesNotContain(evidence, log, StringComparison.Ordinal));
        });
        Assert.DoesNotContain("output secret", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task V2ReportDoesNotExposeUnsafeProviderMetadata()
    {
        var report = await CreateRunner(new ExtractionHandler(), new RetrievalHandler(), new EvaluationHandler())
            .RunV2Async(BenchmarkWorkflowSelection.Extraction);
        var unsafeReport = report with
        {
            Cases = report.Cases.Select(outcome => outcome with
            {
                ModelSnapshot = "gpt-6-luna-secret/unsafe",
                ProviderUsage = new BenchmarkTokenUsage(-1, 10_000_001)
            }).ToArray()
        };
        using var output = new StringWriter();
        BenchmarkV2ReportWriter.Write(unsafeReport, output);
        Assert.DoesNotContain("secret/unsafe", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("provider_usage", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunnerExecutesOnlyTheSelectedV2WorkflowAndKeepsV1ManifestSeparate()
    {
        var extractionHandler = new ExtractionHandler();
        var retrievalHandler = new RetrievalHandler();
        var evaluationHandler = new EvaluationHandler();
        var runner = CreateRunner(extractionHandler, retrievalHandler, evaluationHandler);

        var report = await runner.RunV2Async(BenchmarkWorkflowSelection.Extraction);

        Assert.Equal(5, report.Cases.Count);
        Assert.Equal(5, extractionHandler.CallCount);
        Assert.Equal(0, retrievalHandler.CallCount);
        Assert.Equal(0, evaluationHandler.CallCount);
        var manifest = Assert.Single(report.Manifest.Workflows);
        Assert.Equal("extraction", manifest.Workflow);
        Assert.Equal(SyntheticExtractionBenchmarkV2.DatasetVersion, manifest.DatasetVersion);
        Assert.Equal(SyntheticExtractionBenchmarkV2.RubricVersion, manifest.RubricVersion);
        Assert.Equal("2", report.Manifest.ManifestVersion);

        var v1Manifest = BenchmarkRunManifestFactory.Create(new BenchmarkReport([], [], false));
        Assert.Equal("c9636611a38fae050ba73bf19cb4f9e9d77c9bcc308e7f86e4600487c69afdff", v1Manifest.DatasetHash);
        Assert.Equal("ea848662047c4a20b0a27fa45e014898232b8d5ada734175aa743f8da591a8af", v1Manifest.RubricHash);
        Assert.Equal(
            "d2273607e422dbe5dd3d1ab7d008dde199e4a8868fb895403c1fe1b2d8db8083",
            v1Manifest.ScorerHash);
    }

    [Fact]
    public void V2ScorerFingerprintsNormalizeLfCrlfAndLoneCrAndPreservePinnedHashes()
    {
        var outcomes = SyntheticExtractionBenchmarkV2.Cases
            .Select(testCase => new BenchmarkV2CaseOutcome(testCase.Id, "extraction", true, [], [], 1))
            .Concat(RetrievalGenerationBenchmarkV2.Cases.Select(testCase =>
                new BenchmarkV2CaseOutcome(testCase.Id, "retrieval", true, [], [], 1)))
            .Concat(AnswerEvaluationBenchmarkV2.Cases.Select(testCase =>
                new BenchmarkV2CaseOutcome(testCase.Id, "evaluation", true, [], [], 1)))
            .ToArray();

        var manifest = BenchmarkV2RunManifestFactory.Create(outcomes);
        var expected = new (string Workflow, IReadOnlyList<string> Resources, string PinnedScorerHash)[]
        {
            ("extraction", BenchmarkV2RunManifestFactory.ExtractionScorerResources,
                "38bbf5a312ffb44cea4074889d7e907aff0011f321364bcba93fd4668d338728"),
            ("retrieval", BenchmarkV2RunManifestFactory.RetrievalScorerResources,
                "d6b81faf7fed2ed86fcd1244e08c7397a454a45bd42bbc9c92e70ad564d6bd5f"),
            ("evaluation", BenchmarkV2RunManifestFactory.EvaluationScorerResources,
                "54a71f949395a78fdc54bd86df62c3e81f4aa7bd48e76c3647d18f3274a9468b")
        };

        Assert.Equal(expected.Length, manifest.Workflows.Count);
        for (var index = 0; index < expected.Length; index++)
        {
            var (workflow, resources, pinnedHash) = expected[index];
            Assert.Equal(workflow, manifest.Workflows[index].Workflow);
            Assert.Equal(pinnedHash, manifest.Workflows[index].ScorerHash);

            foreach (var lineEnding in new[] { "\n", "\r\n", "\r" })
            {
                var actualHash = BenchmarkV2RunManifestFactory.HashScorerResources(
                    resources,
                    resourceName =>
                    {
                        using var embedded = typeof(BenchmarkV2RunManifestFactory).Assembly
                            .GetManifestResourceStream(resourceName)
                            ?? throw new InvalidOperationException(
                                $"Missing embedded resource {resourceName}.");
                        using var reader = new StreamReader(embedded, Encoding.UTF8);
                        var canonical = reader.ReadToEnd()
                            .Replace("\r\n", "\n", StringComparison.Ordinal)
                            .Replace("\r", "\n", StringComparison.Ordinal);
                        var converted = lineEnding == "\n"
                            ? canonical
                            : canonical.Replace("\n", lineEnding, StringComparison.Ordinal);
                        return new MemoryStream(Encoding.UTF8.GetBytes(converted));
                    });

                Assert.Equal(pinnedHash, actualHash);
            }
        }
    }

    [Fact]
    public void V2ScorerMaterialNormalizesLineEndingsAcrossSyntheticStreams()
    {
        string[] resources = ["Resource.One.cs", "Resource.Two.cs"];
        const string lfFirst = "public class First\n{\n    public int Value => 1;\n}\n";
        const string lfSecond = "public class Second\n{\n    public string Name => \"v2\";\n}\n";

        var lfHash = HashSynthetic(lfFirst, lfSecond);
        var crlfHash = HashSynthetic(
            lfFirst.Replace("\n", "\r\n", StringComparison.Ordinal),
            lfSecond.Replace("\n", "\r\n", StringComparison.Ordinal));
        var loneCrHash = HashSynthetic(
            lfFirst.Replace("\n", "\r", StringComparison.Ordinal),
            lfSecond.Replace("\n", "\r", StringComparison.Ordinal));
        var mixedHash = HashSynthetic(
            "public class First\r\n{\r    public int Value => 1;\n}\r\n",
            "public class Second\r{\r\n    public string Name => \"v2\";\n}\r");
        var changedHash = HashSynthetic(
            lfFirst.Replace("1", "2", StringComparison.Ordinal),
            lfSecond);

        Assert.Equal(lfHash, crlfHash);
        Assert.Equal(lfHash, loneCrHash);
        Assert.Equal(lfHash, mixedHash);
        Assert.NotEqual(lfHash, changedHash);

        string HashSynthetic(string first, string second) =>
            BenchmarkV2RunManifestFactory.HashScorerResources(
                resources,
                name => new MemoryStream(Encoding.UTF8.GetBytes(name == resources[0] ? first : second)));
    }

    [Theory]
    [InlineData(LunaExperimentArm.InstructionsOnly)]
    [InlineData(LunaExperimentArm.InstructionsAndReducedContext)]
    public async Task ExperimentUsesSameAdaptersAndScorers(LunaExperimentArm experiment)
    {
        var baseline = await CreateRunner(new ExtractionHandler(), new RetrievalHandler(), new EvaluationHandler())
            .RunV2Async();
        var extraction = new ExtractionHandler();
        var retrieval = new RetrievalHandler();
        var evaluation = new EvaluationHandler();
        var report = await CreateRunner(extraction, retrieval, evaluation, experiment).RunV2Async();

        Assert.Equal(baseline.Cases.Count, report.Cases.Count);
        for (var index = 0; index < baseline.Cases.Count; index++)
        {
            Assert.Equal(baseline.Cases[index].CaseId, report.Cases[index].CaseId);
            Assert.Equal(baseline.Cases[index].Passed, report.Cases[index].Passed);
            Assert.Equal(baseline.Cases[index].ResultCodes, report.Cases[index].ResultCodes);
            Assert.Equal(baseline.Cases[index].Categories, report.Cases[index].Categories);
        }
        Assert.Equal((5, 6, 6), (extraction.CallCount, retrieval.CallCount, evaluation.CallCount));
        for (var index = 0; index < 3; index++)
        {
            var oldManifest = baseline.Manifest.Workflows[index];
            var manifest = report.Manifest.Workflows[index];
            Assert.Equal((oldManifest.DatasetHash, oldManifest.RubricHash, oldManifest.ScorerHash),
                (manifest.DatasetHash, manifest.RubricHash, manifest.ScorerHash));
            var workflowVersion = LunaContextExperimentHandler.VersionFor(experiment, manifest.Workflow);
            Assert.Equal(
                workflowVersion is null ? oldManifest.PromptVersion : oldManifest.PromptVersion + "+" + workflowVersion,
                manifest.PromptVersion);
        }

        foreach (var (handler, workflow) in new (FakeHandler Handler, string Workflow)[]
        {
            (extraction, "extraction"),
            (retrieval, "retrieval"),
            (evaluation, "evaluation")
        })
        {
            using var request = JsonDocument.Parse(handler.LastRequest!);
            var input = request.RootElement.GetProperty("input");
            Assert.Contains(LunaContextExperimentHandler.InstructionsVersion, input[0].GetProperty("content").GetString());
            using var context = JsonDocument.Parse(input[1].GetProperty("content").GetString()!);
            Assert.False(context.RootElement.TryGetProperty("deterministic_aids", out _));
            if (workflow == "retrieval")
            {
                var concept = context.RootElement.GetProperty("concepts")[0];
                Assert.Equal(experiment == LunaExperimentArm.InstructionsOnly,
                    concept.TryGetProperty("evidence", out _));
            }
            else if (workflow == "extraction")
            {
                Assert.True(context.RootElement.TryGetProperty("untrusted_source_text", out _));
            }
            else
            {
                Assert.True(context.RootElement.TryGetProperty("untrusted_evaluation_context", out _));
            }
            Assert.False(request.RootElement.GetProperty("store").GetBoolean());
        }

        using var output = new StringWriter();
        BenchmarkV2ReportWriter.Write(report, output);
        var manifestLine = output.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Single(line => line.StartsWith("manifest_v2=", StringComparison.Ordinal));
        using var serializedManifest = JsonDocument.Parse(manifestLine["manifest_v2=".Length..]);
        var serializedWorkflows = serializedManifest.RootElement.GetProperty("workflows");
        foreach (var workflow in report.Manifest.Workflows)
        {
            var serializedWorkflow = Assert.Single(
                serializedWorkflows.EnumerateArray(),
                item => item.GetProperty("workflow").GetString() == workflow.Workflow);
            Assert.Equal(workflow.PromptVersion, serializedWorkflow.GetProperty("promptVersion").GetString());
        }
        Assert.DoesNotContain(SyntheticExtractionBenchmarkV2.Cases[0].Source, output.ToString());
    }

    private static BenchmarkRunner CreateRunner(
        ExtractionHandler extractionHandler,
        RetrievalHandler retrievalHandler,
        EvaluationHandler evaluationHandler,
        LunaExperimentArm experiment = LunaExperimentArm.None)
    {
        var extractionClient = new HttpClient(experiment != LunaExperimentArm.None
            ? new LunaContextExperimentHandler("extraction", experiment, extractionHandler) : extractionHandler);
        var retrievalClient = new HttpClient(experiment != LunaExperimentArm.None
            ? new LunaContextExperimentHandler("retrieval", experiment, retrievalHandler) : retrievalHandler);
        var evaluationClient = new HttpClient(experiment != LunaExperimentArm.None
            ? new LunaContextExperimentHandler("evaluation", experiment, evaluationHandler) : evaluationHandler);
        return new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(
                extractionClient,
                TestApiKey,
                new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 15, 0, 20)),
            new OpenAiRetrievalItemGenerator(
                retrievalClient,
                TestApiKey,
                new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 18, 0, 20)),
            new OpenAiAnswerEvaluator(
                evaluationClient,
                TestApiKey,
                new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 18, 0, 20)),
            experiment,
            timeProvider: FixedClock.Instance);
    }

    private sealed class FixedClock : TimeProvider
    {
        public static readonly FixedClock Instance = new();
        private static readonly DateTimeOffset FixedUtc = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => FixedUtc;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => FixedUtc.UtcTicks;
    }

    private abstract class FakeHandler : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public string? LastRequest { get; private set; }

        protected abstract string GetOutput(int index);

        protected virtual string GetOutput(int index, string requestBody) => GetOutput(index);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return SendResponseAsync(request, cancellationToken);
        }

        private async Task<HttpResponseMessage> SendResponseAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            LastRequest = requestBody;
            var outputText = GetOutput(CallCount++, requestBody);
            var body = JsonSerializer.Serialize(new
            {
                id = "sensitive-provider-request-id",
                model = "gpt-6-luna-2026-11-18",
                status = "completed",
                output = new[]
                {
                    new
                    {
                        content = new[]
                        {
                            new { type = "output_text", text = outputText }
                        }
                    }
                }
            }, JsonOptions);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }

        protected static string SerializeOutput<T>(T output) =>
            JsonSerializer.Serialize(output, JsonOptions);

        protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };
    }

    private sealed class ExtractionHandler : FakeHandler
    {
        protected override string GetOutput(int index)
        {
            var testCase = SyntheticExtractionBenchmarkV2.Cases[index];
            var output = index == 0
                ? testCase.Output with
                {
                    Concepts =
                    [
                        testCase.Output.Concepts[0] with { Definition = "Information encoded by bits." }
                    ]
                }
                : testCase.Output;
            return SerializeOutput(output);
        }
    }

    private sealed class RetrievalHandler : FakeHandler
    {
        protected override string GetOutput(int index) =>
            throw new InvalidOperationException("The retrieval fake requires its projected request.");

        protected override string GetOutput(int index, string requestBody)
        {
            var testCase = RetrievalGenerationBenchmarkV2.Cases[index];
            var selections = index switch
            {
                0 => [new RetrievalGenerationBenchmarkV2Selection("Recall", ["Binary encoding"])],
                1 => [new RetrievalGenerationBenchmarkV2Selection("Recall", ["Evaporation"])],
                2 => [new RetrievalGenerationBenchmarkV2Selection("Explanation", ["Mutex"])],
                3 => [testCase.AcceptedSelections[0]],
                4 => [new RetrievalGenerationBenchmarkV2Selection("MultipleChoice", ["Temperature control"])],
                5 => testCase.AcceptedSelections
                    .Where(selection => selection.ExerciseType == "Recall")
                    .ToArray(),
                _ => throw new ArgumentOutOfRangeException(nameof(index))
            };

            using var requestDocument = JsonDocument.Parse(requestBody);
            var projectionJson = requestDocument.RootElement
                .GetProperty("input")[1]
                .GetProperty("content")
                .GetString();
            using var projection = JsonDocument.Parse(projectionJson!);
            var original = projection.RootElement;
            var conceptAliases = original.GetProperty("concepts")
                .EnumerateArray()
                .ToDictionary(
                    concept => concept.GetProperty("name").GetString()!,
                    concept => concept.GetProperty("alias").GetString()!,
                    StringComparer.Ordinal);
            var relationshipAliases = original.GetProperty("relationships")
                .EnumerateArray()
                .ToDictionary(
                    connection => (
                        From: connection.GetProperty("fromConceptAlias").GetString()!,
                        To: connection.GetProperty("toConceptAlias").GetString()!,
                        Type: connection.GetProperty("type").GetString()!),
                    connection => connection.GetProperty("alias").GetString()!);
            var providerItems = selections.Select(selection =>
            {
                var aliases = selection.ConceptNames.Select(name => conceptAliases[name]).ToArray();
                var relationshipAlias = selection.RelationshipFromName is null
                    ? null
                    : relationshipAliases[(
                        conceptAliases[selection.RelationshipFromName],
                        conceptAliases[selection.RelationshipToName!],
                        selection.RelationshipType!.Value.ToString())];
                return new
                {
                    exerciseType = selection.ExerciseType,
                    conceptAliases = aliases,
                    relationshipAlias
                };
            }).ToArray();
            return SerializeOutput(new
            {
                version = RetrievalItemGenerationVersions.Current,
                items = providerItems
            });
        }
    }

    private sealed class EvaluationHandler : FakeHandler
    {
        protected override string GetOutput(int index)
        {
            var testCase = AnswerEvaluationBenchmarkV2.Cases[index];
            var expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id);
            var evidence = testCase.Input.ReferenceAnswer;
            var result = new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                expected.Correctness,
                [],
                expected.HasMisconception
                    ?
                    [
                        new AnswerEvaluationFinding(
                            "There are 13 seeds in total",
                            evidence,
                            testCase.Input.Answer)
                    ]
                    : [],
                [evidence],
                evidence,
                SchedulingRating.Good,
                0.9,
                null,
                false,
                expected.Completeness,
                expected.ConceptualUnderstanding,
                expected.Relevance);

            if (index == 0)
            {
                result = result with { Completeness = AnswerCompleteness.Partial };
            }
            else if (index == 1)
            {
                result = result with
                {
                    EvidenceUsed = ["output secret"],
                    Feedback = "output secret"
                };
            }

            return SerializeOutput(result);
        }
    }
}
