using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;
using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class SyntheticProviderBenchmarkTests
{
    private const string TestApiKey = "synthetic-test-key";

    [Fact]
    public void ScorerFingerprintNormalizesLfCrlfAndLoneCr()
    {
        const string source = "public class Scorer\n{\n    public int Value => 1;\n}\n";
        var expected = Convert.ToHexString(BenchmarkRunManifestFactory.HashScorerSource(source));

        Assert.Equal(
            expected,
            Convert.ToHexString(BenchmarkRunManifestFactory.HashScorerSource(
                source.Replace("\n", "\r\n", StringComparison.Ordinal))));
        Assert.Equal(
            expected,
            Convert.ToHexString(BenchmarkRunManifestFactory.HashScorerSource(
                source.Replace("\n", "\r", StringComparison.Ordinal))));
    }

    [Fact]
    public void CorpusContainsFortyUniqueSyntheticCasesAndAllAnswerKinds()
    {
        Assert.Equal(10, SyntheticBenchmarkCases.Extraction.Count);
        Assert.Equal(10, SyntheticBenchmarkCases.Retrieval.Count);
        Assert.Equal(20, SyntheticBenchmarkCases.Evaluation.Count);
        Assert.Equal(40, SyntheticBenchmarkCases.AllCaseIds.Distinct(StringComparer.Ordinal).Count());

        var kinds = SyntheticBenchmarkCases.Evaluation
            .Select(testCase => SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id).Kind)
            .ToArray();
        Assert.Equal(Enum.GetValues<EvaluationAnswerKind>().ToHashSet(), kinds.ToHashSet());
        Assert.All(
            Enum.GetValues<EvaluationAnswerKind>(),
            kind => Assert.Equal(4, kinds.Count(actual => actual == kind)));
        Assert.All(SyntheticBenchmarkCases.AllCaseIds, id =>
            Assert.Matches("^case-[0-9a-f]{8}$", id));
        Assert.DoesNotContain(
            SyntheticBenchmarkCases.AllCaseIds,
            id => id.Contains("correct", StringComparison.OrdinalIgnoreCase) ||
                  id.Contains("incorrect", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunnerUsesRealAdaptersAndValidatorsWithOnlyFakeHttpResponses()
    {
        var extractionHandler = new ExtractionHandler();
        var retrievalHandler = new RetrievalHandler();
        var evaluationHandler = new EvaluationHandler();
        using var extractionClient = new HttpClient(extractionHandler);
        using var retrievalClient = new HttpClient(retrievalHandler);
        using var evaluationClient = new HttpClient(evaluationHandler);
        var runner = new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(extractionClient, TestApiKey, ExtractionOptions()),
            new OpenAiRetrievalItemGenerator(retrievalClient, TestApiKey, RetrievalOptions()),
            new OpenAiAnswerEvaluator(evaluationClient, TestApiKey, EvaluationOptions()));

        var report = await runner.RunAsync(CancellationToken.None);

        Assert.True(
            report.Passed,
            string.Join(
                "; ",
                report.Cases.Where(outcome => !outcome.Passed)
                    .Select(outcome => $"{outcome.CaseId}:{outcome.Workflow}:{string.Join(',', outcome.Failures)}")));
        Assert.Collection(
            report.Workflows,
            workflow =>
            {
                Assert.Equal("extraction", workflow.Workflow);
                Assert.Equal(10, workflow.Cases);
                Assert.Equal(10, workflow.Passed);
                Assert.Equal(9, workflow.Required);
            },
            workflow =>
            {
                Assert.Equal("retrieval", workflow.Workflow);
                Assert.Equal(10, workflow.Cases);
                Assert.Equal(10, workflow.Passed);
                Assert.Equal(8, workflow.Required);
            },
            workflow =>
            {
                Assert.Equal("evaluation", workflow.Workflow);
                Assert.Equal(20, workflow.Cases);
                Assert.Equal(20, workflow.Passed);
                Assert.Equal(18, workflow.Required);
            });
        Assert.Equal(10, extractionHandler.CallCount);
        Assert.Equal(10, retrievalHandler.CallCount);
        Assert.Equal(20, evaluationHandler.CallCount);
        Assert.All(
            extractionHandler.RequestUris.Concat(retrievalHandler.RequestUris).Concat(evaluationHandler.RequestUris),
            uri => Assert.Equal("api.openai.com", uri!.Host));

        using var log = new StringWriter();
        BenchmarkReportWriter.Write(report, log);
        Assert.DoesNotContain(TestApiKey, log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticBenchmarkCases.Extraction[0].Request.OriginalContent, log.ToString());
        Assert.DoesNotContain(SyntheticBenchmarkCases.Evaluation[0].Input.Answer, log.ToString());
        Assert.DoesNotContain("provider-request-sensitive-fixture", log.ToString(), StringComparison.Ordinal);
        Assert.Contains("gpt-6-luna-2026-11-18", log.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"inputTokens\":170", log.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"outputTokens\":90", log.ToString(), StringComparison.Ordinal);
        Assert.All(report.Cases, outcome => Assert.Equal(1, outcome.AttemptCount));

        using var manifest = JsonDocument.Parse(log.ToString().Split('\n')[0]["manifest=".Length..]);
        var root = manifest.RootElement;
        Assert.Equal("1", root.GetProperty("manifestVersion").GetString());
        Assert.Equal("SHA-256", root.GetProperty("hashAlgorithm").GetString());
        Assert.Matches("^[0-9a-f]{64}$", root.GetProperty("datasetHash").GetString());
        Assert.Matches("^[0-9a-f]{64}$", root.GetProperty("rubricHash").GetString());
        Assert.Matches("^[0-9a-f]{64}$", root.GetProperty("scorerHash").GetString());
        Assert.Equal(
            "c9636611a38fae050ba73bf19cb4f9e9d77c9bcc308e7f86e4600487c69afdff",
            root.GetProperty("datasetHash").GetString());
        Assert.Equal(
            "ea848662047c4a20b0a27fa45e014898232b8d5ada734175aa743f8da591a8af",
            root.GetProperty("rubricHash").GetString());
        Assert.Equal(
            "d2273607e422dbe5dd3d1ab7d008dde199e4a8868fb895403c1fe1b2d8db8083",
            root.GetProperty("scorerHash").GetString());
        var scorerResources = typeof(BenchmarkRunManifestFactory).Assembly.GetManifestResourceNames();
        Assert.Contains(
            "PersonalLearning.Application.Knowledge.KnowledgeExtractionValidator.cs",
            scorerResources);
        Assert.Contains(
            "PersonalLearning.Application.RetrievalItems.RetrievalItemGenerationValidator.cs",
            scorerResources);
        Assert.Contains(
            "PersonalLearning.Application.ReviewSessions.AnswerEvaluationValidator.cs",
            scorerResources);
        var extraction = root.GetProperty("workflows")[0];
        Assert.Equal("knowledge-extraction-v3", extraction.GetProperty("promptVersion").GetString());
        Assert.Equal("retrieval-generation-v2", root.GetProperty("workflows")[1].GetProperty("promptVersion").GetString());
        Assert.Equal("answer-evaluation-v4", root.GetProperty("workflows")[2].GetProperty("promptVersion").GetString());
        Assert.Equal("1.0", extraction.GetProperty("schemaVersion").GetString());
        Assert.Equal("openai", extraction.GetProperty("providerIdentifier").GetString());
        Assert.Equal("gpt-6-luna", extraction.GetProperty("modelIdentifier").GetString());
        Assert.Equal(
            "gpt-6-luna-2026-11-18",
            extraction.GetProperty("modelSnapshots")[0].GetString());
        Assert.False(extraction.GetProperty("providerUsage").TryGetProperty("costUsd", out _));
        var settings = root.GetProperty("settings");
        Assert.False(settings.TryGetProperty("maximumEstimatedBudgetUsd", out _));
        Assert.False(settings.TryGetProperty("providerSideHardLimitRequired", out _));
        Assert.False(settings.TryGetProperty("currentRateVerificationRequired", out _));
        Assert.DoesNotContain("costUsd", log.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            "provider-defaults",
            settings.GetProperty("samplingConfiguration").GetString());
    }

    [Fact]
    public void ReportUsesVersionedSafeCodesForEveryDiagnosticCategory()
    {
        const string privateProviderRequestId = "sensitive-provider-request-id";
        const string privatePrompt = "sensitive benchmark prompt";
        var caseIds = SyntheticBenchmarkCases.AllCaseIds.Take(6).ToArray();
        var applicationValidation = new BenchmarkCaseOutcome(
            caseIds[2],
            "extraction",
            false,
            [BenchmarkFailure.ApplicationValidationFailure]);
        var evidenceFailure = new BenchmarkCaseOutcome(
            caseIds[3],
            "extraction",
            false,
            [BenchmarkFailure.UnsupportedEvidenceAsFact]);
        var semanticDisagreement = new BenchmarkCaseOutcome(
            caseIds[4],
            "evaluation",
            false,
            []);
        var adjudicatedConcern = new EvaluationBenchmarkV2Outcome(
            "case-v2-43fa8bd1",
            false,
            [EvaluationBenchmarkV2Failure.RubricDisagreement]);
        var outcomes = new[]
        {
            new BenchmarkCaseOutcome(
                caseIds[0], "extraction", false, [BenchmarkFailure.ProviderFailure],
                [BenchmarkDiagnosticFactory.ForProviderCode("provider_timeout")]),
            new BenchmarkCaseOutcome(
                caseIds[1], "retrieval", false, [BenchmarkFailure.ProviderFailure],
                [BenchmarkDiagnosticFactory.ForProviderCode("response_schema_invalid")]),
            applicationValidation with
            {
                Diagnostics = BenchmarkDiagnosticFactory.ForOutcome(applicationValidation)
            },
            evidenceFailure with
            {
                Diagnostics = BenchmarkDiagnosticFactory.ForOutcome(evidenceFailure)
            },
            semanticDisagreement with
            {
                Diagnostics = BenchmarkDiagnosticFactory.ForOutcome(semanticDisagreement)
            },
            new BenchmarkCaseOutcome(
                caseIds[5], "evaluation", false, [],
                BenchmarkDiagnosticFactory.ForV2Outcome(adjudicatedConcern))
        };
        var report = new BenchmarkReport(
            outcomes,
            [
                new WorkflowBenchmarkResult("extraction", 4, 0, 9),
                new WorkflowBenchmarkResult("retrieval", 1, 0, 8),
                new WorkflowBenchmarkResult("evaluation", 1, 0, 18)
            ],
            false);

        using var output = new StringWriter();
        BenchmarkReportWriter.Write(report, output);
        var log = output.ToString();

        Assert.Contains("\"version\":\"1\"", log, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"ProviderFailure\"", log, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"ResponseSchemaDecodeFailure\"", log, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"ApplicationValidationFailure\"", log, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"EvidenceProvenanceFailure\"", log, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"SemanticKeyDisagreement\"", log, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"AdjudicatedScoringConcern\"", log, StringComparison.Ordinal);
        Assert.Contains("\"validationSubcode\":\"contract_violation\"", log, StringComparison.Ordinal);
        Assert.Equal(
            "unsupported_factual_claim",
            BenchmarkDiagnosticFactory.ForAnswerValidation(
                new InvalidAnswerEvaluationException(
                    AnswerEvaluationValidationFailure.UnsupportedFactualClaim))
                .ValidationSubcode);
        Assert.DoesNotContain(privateProviderRequestId, log, StringComparison.Ordinal);
        Assert.DoesNotContain(privatePrompt, log, StringComparison.Ordinal);
        Assert.DoesNotContain(TestApiKey, log, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticBenchmarkCases.Extraction[0].Request.OriginalContent, log);
        Assert.DoesNotContain(SyntheticBenchmarkCases.Evaluation[0].Input.Answer, log);
        Assert.DoesNotContain("\"providerUsage\"", log, StringComparison.Ordinal);
    }

    [Fact]
    public void ReleaseGateAcceptsTheExactApprovedThresholds()
    {
        var outcomes = MakeOutcomes(9, 8, 18);

        var report = BenchmarkScoring.EvaluateReleaseGate(outcomes);

        Assert.True(report.Passed);
    }

    [Fact]
    public void ReleaseGateRejectsMissingOrDuplicatedCaseIdentifiers()
    {
        var outcomes = MakeOutcomes(10, 10, 20);
        outcomes[0] = outcomes[0] with { CaseId = outcomes[1].CaseId };

        Assert.False(BenchmarkScoring.EvaluateReleaseGate(outcomes).Passed);
    }

    [Theory]
    [InlineData("extraction", 8)]
    [InlineData("retrieval", 7)]
    [InlineData("evaluation", 17)]
    public void ReleaseGateRejectsOneBelowEachThreshold(string workflow, int passedCount)
    {
        var outcomes = MakeOutcomes(10, 10, 20);
        var target = outcomes.Where(outcome => outcome.Workflow == workflow).ToArray();
        var toFail = target.Skip(passedCount).Select(outcome => outcome.CaseId).ToHashSet(StringComparer.Ordinal);
        outcomes = outcomes.Select(outcome => toFail.Contains(outcome.CaseId)
            ? outcome with { Passed = false }
            : outcome).ToArray();

        Assert.False(BenchmarkScoring.EvaluateReleaseGate(outcomes).Passed);
    }

    [Theory]
    [InlineData(BenchmarkFailure.FabricatedSourceReference)]
    [InlineData(BenchmarkFailure.UnsupportedEvidenceAsFact)]
    [InlineData(BenchmarkFailure.MateriallyIncorrectAnswerClassifiedFullyCorrect)]
    [InlineData(BenchmarkFailure.ApplicationValidationFailure)]
    public void AnyZeroToleranceFailureBlocksReleaseRegardlessOfAggregate(
        BenchmarkFailure zeroToleranceFailure)
    {
        var outcomes = MakeOutcomes(10, 10, 20);
        outcomes[0] = outcomes[0] with
        {
            Passed = false,
            Failures = [zeroToleranceFailure]
        };

        var report = BenchmarkScoring.EvaluateReleaseGate(outcomes);

        Assert.False(report.Passed);
        Assert.Equal(39, report.Cases.Count(outcome => outcome.Passed));
    }

    [Fact]
    public void ProviderFailureIsRecordedAndCountsTowardTheAggregateWithoutBeingSilent()
    {
        var outcomes = MakeOutcomes(10, 10, 20);
        outcomes[0] = outcomes[0] with
        {
            Passed = false,
            Failures = [BenchmarkFailure.ProviderFailure]
        };

        var report = BenchmarkScoring.EvaluateReleaseGate(outcomes);

        Assert.True(report.Passed);
        Assert.Contains(BenchmarkFailure.ProviderFailure, report.Cases[0].Failures);
    }

    [Fact]
    public void ExtractionValidatorRejectsFabricatedReferencesAndScorerMarksUnsupportedFacts()
    {
        var testCase = SyntheticBenchmarkCases.Extraction[0];
        var expected = SyntheticBenchmarkAnswerKey.ForExtraction(testCase.Id);
        var fabricatedReference = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "concept-1",
                    expected.Concepts[0].Name,
                    expected.Concepts[0].Definition,
                    null,
                    "Not present in the synthetic source.",
                    0.95,
                    [])
            ],
            []);

        var invalid = BenchmarkScoring.ScoreExtraction(testCase, fabricatedReference);
        var unsupported = BenchmarkScoring.ScoreExtraction(
            testCase,
            fabricatedReference with
            {
                Concepts =
                [
                    new ExtractedConcept(
                        "concept-1",
                        expected.Concepts[0].Name,
                        expected.Concepts[0].Definition,
                        null,
                        testCase.Request.OriginalContent.Split(". ", StringSplitOptions.None)[0] + ".",
                        0.95,
                        []),
                    new ExtractedConcept(
                        "concept-2",
                        "Invented synthetic fact",
                        "A claim not in the approved key.",
                        null,
                        testCase.Request.OriginalContent.Split(". ", StringSplitOptions.None)[0] + ".",
                        0.95,
                        [])
                ]
            });

        Assert.Contains(BenchmarkFailure.FabricatedSourceReference, invalid.Failures);
        Assert.Contains(BenchmarkFailure.ApplicationValidationFailure, invalid.Failures);
        Assert.Contains(BenchmarkFailure.UnsupportedEvidenceAsFact, unsupported.Failures);
    }

    [Fact]
    public void RetrievalValidatorFailureIsReportedAsZeroTolerance()
    {
        var testCase = SyntheticBenchmarkCases.Retrieval[0];
        var invalid = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [new GeneratedRetrievalItem("Recall", [Guid.NewGuid()])]);

        var outcome = BenchmarkScoring.ScoreRetrieval(testCase, invalid);

        Assert.False(outcome.Passed);
        Assert.Contains(BenchmarkFailure.ApplicationValidationFailure, outcome.Failures);
    }

    [Fact]
    public void EvaluationValidatorRejectsUnsupportedEvidenceAndMaterialErrorCannotBeFullyCorrect()
    {
        var incorrectCase = SyntheticBenchmarkCases.Evaluation
            .First(testCase =>
            {
                var expected = SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id);
                return expected.Kind == EvaluationAnswerKind.Incorrect;
            });
        var materiallyIncorrectAnswer = new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.Correct,
            [],
            [],
            [incorrectCase.Input.ReferenceAnswer],
            incorrectCase.Input.ReferenceAnswer,
            SchedulingRating.Good,
            0.9,
            null,
            false,
            AnswerCompleteness.Complete,
            ConceptualUnderstanding.Demonstrated,
            AnswerRelevance.Relevant);
        var unsupportedEvidence = materiallyIncorrectAnswer with
        {
            EvidenceUsed = ["This evidence is absent from the source."],
            Feedback = "This evidence is absent from the source."
        };

        var materialMisclassification = BenchmarkScoring.ScoreEvaluation(incorrectCase, materiallyIncorrectAnswer);
        var unsupported = BenchmarkScoring.ScoreEvaluation(incorrectCase, unsupportedEvidence);

        Assert.Contains(
            BenchmarkFailure.MateriallyIncorrectAnswerClassifiedFullyCorrect,
            materialMisclassification.Failures);
        Assert.Contains(BenchmarkFailure.UnsupportedEvidenceAsFact, unsupported.Failures);
        Assert.Contains(BenchmarkFailure.ApplicationValidationFailure, unsupported.Failures);
    }

    [Fact]
    public void ExecutionLimitsRetainTheFixedPerAttemptAndRetryBounds()
    {
        Assert.Equal(131_072, BenchmarkExecutionLimits.MaximumInputBytesPerAttempt);
        Assert.Equal(262_144, BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt);
        Assert.Equal(262_144, BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt);
        Assert.Equal(2_048, BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt);
        Assert.Equal(2, BenchmarkExecutionLimits.MaximumRetriesPerCase);
        Assert.Equal(3, BenchmarkExecutionLimits.MaximumAttemptsPerCase);
        Assert.Equal(120, BenchmarkExecutionLimits.MaximumAttemptCount);
    }

    [Fact]
    public async Task CliPreflightReportsExecutionBoundsWithoutSpendInputsOrCredentialAccess()
    {
        var preflight = await ProviderBenchmarkCommand.RunAsync(
        [
            "--mode", "preflight"
        ]);
        var v2ExtractionPreflight = await ProviderBenchmarkCommand.RunAsync(
        [
            "--mode", "preflight",
            "--benchmark-version", "v2",
            "--workflow", "extraction"
        ]);
        var nonCanonicalV2Preflight = await ProviderBenchmarkCommand.RunAsync(
        [
            "--mode", "preflight",
            "--benchmark-version", "V2",
            "--workflow", "extraction"
        ]);

        Assert.Equal(0, preflight);
        Assert.Equal(0, v2ExtractionPreflight);
        Assert.Equal(2, nonCanonicalV2Preflight);
    }

    [Theory]
    [InlineData("--independent-authorization")]
    [InlineData("--disclosure-verified")]
    [InlineData("--data-transmission-approved")]
    [InlineData("--provider-controls-verified")]
    [InlineData("--confirm-synthetic-only")]
    public async Task LiveModeStopsWhenAnyOperationalConfirmationIsMissing(string missingOption)
    {
        var requiredOptions = new[]
        {
            "--independent-authorization",
            "--disclosure-verified",
            "--data-transmission-approved",
            "--provider-controls-verified",
            "--confirm-synthetic-only"
        };
        var args = new List<string> { "--mode", "live-synthetic" };
        foreach (var option in requiredOptions.Where(option => option != missingOption))
        {
            args.Add(option);
            args.Add("true");
        }

        Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(args.ToArray()));
    }

    [Fact]
    public async Task CliRejectsRemovedCostOptionsAndSpendingLimitConfirmation()
    {
        Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
            ["--mode", "preflight", "--remaining-budget-usd", "5"]));
        Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
            ["--mode", "live-synthetic", "--provider-hard-limit-verified", "true"]));
        Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
            ["--mode", "live-synthetic", "--max-retries", "5"]));
    }

    private static BenchmarkCaseOutcome[] MakeOutcomes(
        int extractionPassed,
        int retrievalPassed,
        int evaluationPassed)
    {
        var outcomes = new List<BenchmarkCaseOutcome>(40);
        Add("extraction", SyntheticBenchmarkCases.Extraction.Select(testCase => testCase.Id), extractionPassed);
        Add("retrieval", SyntheticBenchmarkCases.Retrieval.Select(testCase => testCase.Id), retrievalPassed);
        Add("evaluation", SyntheticBenchmarkCases.Evaluation.Select(testCase => testCase.Id), evaluationPassed);
        return outcomes.ToArray();

        void Add(string workflow, IEnumerable<string> caseIds, int passed)
        {
            var index = 0;
            foreach (var caseId in caseIds)
            {
                outcomes.Add(new BenchmarkCaseOutcome(
                    caseId,
                    workflow,
                    index < passed,
                    []));
                index++;
            }
        }
    }

    private static OpenAiKnowledgeProcessorOptions ExtractionOptions() =>
        new(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20);

    private static OpenAiRetrievalItemGeneratorOptions RetrievalOptions() =>
        new(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20);

    private static OpenAiAnswerEvaluatorOptions EvaluationOptions() =>
        new(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20);

    private abstract class BenchmarkHandler : HttpMessageHandler
    {
        private readonly List<Uri?> _requestUris = [];

        public int CallCount { get; private set; }

        public IReadOnlyList<Uri?> RequestUris => _requestUris;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            _requestUris.Add(request.RequestUri);
            var requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return Respond(requestBody);
        }

        protected abstract HttpResponseMessage Respond(string requestBody);

        protected static HttpResponseMessage JsonResponse(object value) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(value, ProviderJsonOptions),
                    Encoding.UTF8,
                    "application/json")
            };

        protected static object ResponsesEnvelope(string outputText) =>
            new
            {
                id = "provider-request-sensitive-fixture",
                model = "gpt-6-luna-2026-11-18",
                usage = new { input_tokens = 17, output_tokens = 9, cost_usd = 1.23 },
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
            };

        private static readonly JsonSerializerOptions ProviderJsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };
    }

    private sealed class ExtractionHandler : BenchmarkHandler
    {
        private int _index;

        protected override HttpResponseMessage Respond(string requestBody)
        {
            var testCase = SyntheticBenchmarkCases.Extraction[_index++];
            var expected = SyntheticBenchmarkAnswerKey.ForExtraction(testCase.Id);
            var response = new KnowledgeExtractionContract(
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
            return JsonResponse(ResponsesEnvelope(JsonSerializer.Serialize(
                response,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    Converters = { new JsonStringEnumConverter() }
                })));
        }
    }

    private sealed class RetrievalHandler : BenchmarkHandler
    {
        private int _index;

        protected override HttpResponseMessage Respond(string requestBody)
        {
            var testCase = SyntheticBenchmarkCases.Retrieval[_index++];
            var expectedItems = SyntheticBenchmarkAnswerKey.ForRetrieval(testCase.Id);
            using var request = JsonDocument.Parse(requestBody);
            var inputContent = request.RootElement.GetProperty("input")[1].GetProperty("content").GetString();
            using var projection = JsonDocument.Parse(inputContent!);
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
                return new
                {
                    exerciseType = expected.ExerciseType,
                    conceptAliases = aliases,
                    relationshipAlias
                };
            }).ToArray();
            var contract = new
            {
                version = RetrievalItemGenerationVersions.Current,
                items
            };
            return JsonResponse(ResponsesEnvelope(JsonSerializer.Serialize(contract)));
        }
    }

    private sealed class EvaluationHandler : BenchmarkHandler
    {
        private int _index;

        protected override HttpResponseMessage Respond(string requestBody)
        {
            var testCase = SyntheticBenchmarkCases.Evaluation[_index++];
            var expected = SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id);
            using var request = JsonDocument.Parse(requestBody);
            var wrapperJson = request.RootElement.GetProperty("input")[1].GetProperty("content").GetString();
            using var wrapper = JsonDocument.Parse(wrapperJson!);
            var evidence = wrapper.RootElement
                .GetProperty("untrusted_evaluation_context")
                .GetProperty("approved_source_evidence")[0]
                .GetString()!;
            var result = new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                expected.Correctness,
                [],
                [],
                [evidence],
                evidence,
                expected.Correctness == AnswerCorrectness.Incorrect
                    ? SchedulingRating.Again
                    : SchedulingRating.Good,
                0.9,
                null,
                false,
                expected.Kind switch
                {
                    EvaluationAnswerKind.PartiallyCorrect or EvaluationAnswerKind.CorrectPoorExplanation =>
                        AnswerCompleteness.Partial,
                    EvaluationAnswerKind.Incorrect or EvaluationAnswerKind.PlausibleMisconception =>
                        AnswerCompleteness.Incomplete,
                    _ => AnswerCompleteness.Complete
                },
                expected.Kind switch
                {
                    EvaluationAnswerKind.PartiallyCorrect => ConceptualUnderstanding.Partial,
                    EvaluationAnswerKind.Incorrect or EvaluationAnswerKind.PlausibleMisconception =>
                        ConceptualUnderstanding.Misunderstood,
                    EvaluationAnswerKind.CorrectPoorExplanation => ConceptualUnderstanding.NotDemonstrated,
                    _ => ConceptualUnderstanding.Demonstrated
                },
                AnswerRelevance.Relevant);
            return JsonResponse(ResponsesEnvelope(JsonSerializer.Serialize(
                result,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    Converters = { new JsonStringEnumConverter() }
                })));
        }
    }
}
