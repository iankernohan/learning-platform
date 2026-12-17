using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;
using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class BenchmarkComparisonAndTelemetryTests
{
    private const string OpenAiTestKey = "synthetic-openai-secret-key";
    private const string AnthropicTestKey = "synthetic-anthropic-secret-key";
    private const string SensitiveRequestId = "req_sensitive_trace_998877";
    private const string SensitiveErrorText = "Upstream provider raw error detail with secret token xyz-987";
    private const string ValidCommitSha = "7c6479261b4866d516cba05a02db34099c41d7ae";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task MatchedLunaAndHaikuRunsRecordEnvelopeFingerprintsSnapshotsAndParityAcrossAllArms()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero));
        var lunaRuns = new List<BenchmarkRunTelemetry>();
        var haikuRuns = new List<BenchmarkRunTelemetry>();

        foreach (var arm in new[]
                 {
                     LunaExperimentArm.None,
                     LunaExperimentArm.InstructionsOnly,
                     LunaExperimentArm.InstructionsAndReducedContext
                 })
        {
            var lunaReport = await ExecuteFakeV2ArmAsync(
                BenchmarkProviderSelection.Default,
                arm,
                clock,
                returnedModel: arm == LunaExperimentArm.None ? "gpt-6-luna-2026-11-18" : "gpt-6-luna",
                attemptLatencyMs: 120,
                sourceRevision: ValidCommitSha);
            var haikuReport = await ExecuteFakeV2ArmAsync(
                BenchmarkProviderSelection.AnthropicHaiku55,
                arm,
                clock,
                returnedModel: "claude-haiku-5-5",
                attemptLatencyMs: 95,
                sourceRevision: ValidCommitSha);

            Assert.NotNull(lunaReport.Telemetry);
            Assert.NotNull(haikuReport.Telemetry);
            lunaRuns.Add(lunaReport.Telemetry!);
            haikuRuns.Add(haikuReport.Telemetry!);
        }

        // Verify dated snapshot vs undated alias/model ID resolution.
        var lunaBaseline = lunaRuns[0];
        Assert.All(lunaBaseline.Cases, c =>
        {
            Assert.Equal("openai", c.RequestedProvider);
            Assert.Equal("gpt-6-luna", c.RequestedModel);
            Assert.Equal("gpt-6-luna-2026-11-18", c.ReturnedModel);
            Assert.Equal("gpt-6-luna-2026-11-18", c.ModelSnapshot);
            Assert.Equal(BenchmarkSnapshotStatus.DatedSnapshot, c.SnapshotStatus);
        });
        Assert.All(lunaBaseline.Workflows, w => Assert.Equal("single_dated_snapshot", w.SnapshotConsistencyStatus));

        var lunaInstructions = lunaRuns[1];
        Assert.All(lunaInstructions.Cases, c =>
        {
            Assert.Equal("gpt-6-luna", c.ReturnedModel);
            Assert.Equal("unknown", c.ModelSnapshot);
            Assert.Equal(BenchmarkSnapshotStatus.UndatedModelIdentifier, c.SnapshotStatus);
        });
        Assert.All(lunaInstructions.Workflows, w => Assert.Equal("undated_identifier_only", w.SnapshotConsistencyStatus));

        var haikuBaseline = haikuRuns[0];
        Assert.All(haikuBaseline.Cases, c =>
        {
            Assert.Equal("anthropic", c.RequestedProvider);
            Assert.Equal("claude-haiku-5-5", c.RequestedModel);
            Assert.Equal("claude-haiku-5-5", c.ReturnedModel);
            Assert.Equal("unknown", c.ModelSnapshot);
            Assert.Equal(BenchmarkSnapshotStatus.UndatedModelIdentifier, c.SnapshotStatus);
        });

        // Verify dataset, rubric, scorer, canonical schema, prompt, and alias-normalized context hashes match between Luna and Haiku!
        for (var armIndex = 0; armIndex < 3; armIndex++)
        {
            var lRun = lunaRuns[armIndex];
            var hRun = haikuRuns[armIndex];
            Assert.Equal(ValidCommitSha, lRun.SourceRevision);
            Assert.Equal(ValidCommitSha, hRun.SourceRevision);

            for (var wfIndex = 0; wfIndex < 3; wfIndex++)
            {
                var lWf = lRun.Workflows[wfIndex];
                var hWf = hRun.Workflows[wfIndex];
                Assert.Equal(lWf.DatasetHash, hWf.DatasetHash);
                Assert.Equal(lWf.RubricHash, hWf.RubricHash);
                Assert.Equal(lWf.ScorerHash, hWf.ScorerHash);
                Assert.Equal(lWf.PromptVersion, hWf.PromptVersion);
                Assert.Equal(lWf.PromptHash, hWf.PromptHash);
                Assert.Equal(lWf.CanonicalSchemaHash, hWf.CanonicalSchemaHash);
                Assert.Equal(lWf.AggregateContextHash, hWf.AggregateContextHash);

                // OpenAI uses canonical schema; Anthropic strips any remaining bound keywords.
                Assert.Equal(lWf.CanonicalSchemaHash, lWf.ProviderSchemaHash);
                if (hWf.Workflow == "retrieval")
                {
                    Assert.Equal(hWf.CanonicalSchemaHash, hWf.ProviderSchemaHash);
                }
                else
                {
                    Assert.NotEqual(hWf.CanonicalSchemaHash, hWf.ProviderSchemaHash);
                }
            }
        }

        // Verify retrieval context hash changes in luna-minimal-context-v1 while extraction & evaluation stay unchanged from instructions arm.
        Assert.Equal(
            lunaRuns[1].Workflows.Single(w => w.Workflow == "extraction").AggregateContextHash,
            lunaRuns[2].Workflows.Single(w => w.Workflow == "extraction").AggregateContextHash);
        Assert.Equal(
            lunaRuns[1].Workflows.Single(w => w.Workflow == "evaluation").AggregateContextHash,
            lunaRuns[2].Workflows.Single(w => w.Workflow == "evaluation").AggregateContextHash);
        Assert.NotEqual(
            lunaRuns[1].Workflows.Single(w => w.Workflow == "retrieval").AggregateContextHash,
            lunaRuns[2].Workflows.Single(w => w.Workflow == "retrieval").AggregateContextHash);

        // Build matched comparison without requiring rate cards or cost inputs.
        var comparison = BenchmarkComparisonEngine.Compare(
            lunaRuns,
            haikuRuns,
            new BenchmarkComparisonOptions(TimeProvider: clock));

        Assert.Equal("1.0", comparison.ComparisonVersion);
        Assert.Equal("luna-haiku-comparison-v1", comparison.ProtocolVersion);
        Assert.Null(comparison.EstimatedCosts);
        Assert.True(comparison.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Empty(comparison.EnvelopeAndParity.ParityMismatches);
        Assert.Equal(
            "provider_plus_envelope_workflow_comparison",
            comparison.EnvelopeAndParity.ComparisonClassification);

        // Option A stripped constraints explicitly recorded per workflow (18, 0, 2).
        Assert.Collection(
            comparison.EnvelopeAndParity.WorkflowSchemaDifferences,
            ext =>
            {
                Assert.Equal("extraction", ext.Workflow);
                Assert.False(ext.ProviderSchemasIdentical);
                Assert.Equal(0, ext.LeftStrippedConstraintCount);
                Assert.Equal(18, ext.RightStrippedConstraintCount);
            },
            ret =>
            {
                Assert.Equal("retrieval", ret.Workflow);
                Assert.True(ret.ProviderSchemasIdentical);
                Assert.Equal(0, ret.LeftStrippedConstraintCount);
                Assert.Equal(0, ret.RightStrippedConstraintCount);
            },
            eval =>
            {
                Assert.Equal("evaluation", eval.Workflow);
                Assert.False(eval.ProviderSchemasIdentical);
                Assert.Equal(0, eval.LeftStrippedConstraintCount);
                Assert.Equal(2, eval.RightStrippedConstraintCount);
            });

        Assert.Contains(
            comparison.EnvelopeAndParity.SettingDifferences,
            d => d.SettingName == "schemaEnvelopeMode" &&
                 d.LeftValue == "canonical-strict" &&
                 d.RightValue == AnthropicBenchmarkSchemaAdapter.EnvelopeMode);
        Assert.Contains("right_dated_snapshot_unknown", comparison.EnvelopeAndParity.MissingOrUnknownMetadata);
        Assert.Contains("left_region_unknown", comparison.EnvelopeAndParity.MissingOrUnknownMetadata);
        Assert.Contains("right_reasoning_tokens_unreported", comparison.EnvelopeAndParity.MissingOrUnknownMetadata);

        // Exploratory within-provider arm contrasts are generated for both providers and mark identical extraction/evaluation inputs.
        Assert.Equal(12, comparison.ExploratoryWithinProviderContrasts.Count);
        Assert.Contains(
            comparison.ExploratoryWithinProviderContrasts,
            c => c.ProviderIdentifier == "openai" &&
                 c.CandidateArm == LunaContextExperimentHandler.ReducedContextVersion &&
                 c.BaselineArm == LunaContextExperimentHandler.InstructionsVersion &&
                 c.Workflow == "extraction" &&
                 c.InputsIdenticalBetweenArms &&
                 c.IsExploratoryWithinProviderContrast);
        Assert.Contains(
            comparison.ExploratoryWithinProviderContrasts,
            c => c.ProviderIdentifier == "anthropic" &&
                 c.CandidateArm == LunaContextExperimentHandler.ReducedContextVersion &&
                 c.BaselineArm == LunaContextExperimentHandler.InstructionsVersion &&
                 c.Workflow == "retrieval" &&
                 !c.InputsIdenticalBetweenArms);
    }

    [Fact]
    public async Task RetriesLatenciesTokensAndFailureTaxonomyAreCapturedSeparatelyAcrossWorkflows()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 19, 0, 0, TimeSpan.Zero));
        var collector = new BenchmarkTelemetryCollector(
            clock,
            BenchmarkProviderSelection.Default,
            LunaExperimentArm.None,
            ValidCommitSha);

        // Configure 5 extraction cases covering:
        // Case 0: Retry succeeds on attempt 2 (attempt 1 = HTTP 429 with partial token usage; attempt 2 = HTTP 200 with cached+reasoning usage).
        // Case 1: Refusal (HTTP 200 with refusal part + usage).
        // Case 2: Timeout (OperationCanceledException from provider deadline, not caller token).
        // Case 3: Failed retries exhausted (attempt 1 = HttpRequestException, attempt 2 = HTTP 503 no body, attempt 3 = HTTP 500 with usage).
        // Case 4: Provenance + Validation failure (invalid evidence excerpt rejected locally).
        var extractionAttemptByCase = new Dictionary<int, int>();
        var extractionCaseIndex = -1;
        HttpMessageHandler extractionTransport = new ScriptedHandler((req, ct) =>
        {
            var body = req.Content!.ReadAsStringAsync(ct).GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            var userJson = doc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
            using var userDoc = JsonDocument.Parse(userJson);
            var source = userDoc.RootElement.GetProperty("untrusted_source_text").GetString()!;
            var caseIdx = SyntheticExtractionBenchmarkV2.Cases
                .Select((c, i) => (c, i))
                .First(pair => pair.c.Source == source).i;
            extractionCaseIndex = caseIdx;
            var attempt = extractionAttemptByCase.GetValueOrDefault(caseIdx) + 1;
            extractionAttemptByCase[caseIdx] = attempt;

            switch (caseIdx)
            {
                case 0 when attempt == 1:
                    clock.AdvanceMilliseconds(40);
                    return Task.FromResult(JsonHttpResponse(HttpStatusCode.TooManyRequests, new
                    {
                        error = new { message = SensitiveErrorText },
                        usage = new { input_tokens = 30, output_tokens = 0 }
                    }));
                case 0:
                    clock.AdvanceMilliseconds(110);
                    return Task.FromResult(JsonHttpResponse(HttpStatusCode.OK, new
                    {
                        id = SensitiveRequestId,
                        model = "gpt-6-luna-2026-11-18",
                        status = "completed",
                        usage = new
                        {
                            input_tokens = 170,
                            input_tokens_details = new { cached_tokens = 50 },
                            output_tokens = 80,
                            output_tokens_details = new { reasoning_tokens = 20 }
                        },
                        output = new[]
                        {
                            new
                            {
                                content = new[]
                                {
                                    new
                                    {
                                        type = "output_text",
                                        text = JsonSerializer.Serialize(SyntheticExtractionBenchmarkV2.Cases[0].Output, JsonOptions)
                                    }
                                }
                            }
                        }
                    }));
                case 1:
                    clock.AdvanceMilliseconds(60);
                    return Task.FromResult(JsonHttpResponse(HttpStatusCode.OK, new
                    {
                        id = SensitiveRequestId,
                        model = "gpt-6-luna-2026-11-18",
                        status = "completed",
                        usage = new { input_tokens = 90, output_tokens = 10 },
                        output = new[]
                        {
                            new
                            {
                                content = new[]
                                {
                                    new { type = "refusal", refusal = "Refused sensitive content" }
                                }
                            }
                        }
                    }));
                case 2:
                    clock.AdvanceMilliseconds(20_000);
                    throw new TaskCanceledException("Simulated adapter deadline timeout");
                case 3 when attempt == 1:
                    clock.AdvanceMilliseconds(25);
                    throw new HttpRequestException(SensitiveErrorText);
                case 3 when attempt == 2:
                    clock.AdvanceMilliseconds(35);
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                case 3:
                    clock.AdvanceMilliseconds(45);
                    return Task.FromResult(JsonHttpResponse(HttpStatusCode.InternalServerError, new
                    {
                        error = new { message = SensitiveErrorText },
                        usage = new { input_tokens = 50, output_tokens = 5 }
                    }));
                default:
                    clock.AdvanceMilliseconds(80);
                    var badProvenance = SyntheticExtractionBenchmarkV2.Cases[4].Output with
                    {
                        Concepts =
                        [
                            SyntheticExtractionBenchmarkV2.Cases[4].Output.Concepts[0] with
                            {
                                Evidence = "Fabricated quote absent from original source."
                            }
                        ],
                        Relationships = []
                    };
                    return Task.FromResult(JsonHttpResponse(HttpStatusCode.OK, new
                    {
                        model = "gpt-6-luna-2026-11-18",
                        status = "completed",
                        usage = new { input_tokens = 100, output_tokens = 40 },
                        output = new[]
                        {
                            new
                            {
                                content = new[]
                                {
                                    new
                                    {
                                        type = "output_text",
                                        text = JsonSerializer.Serialize(badProvenance, JsonOptions)
                                    }
                                }
                            }
                        }
                    }));
            }
        });

        using var extractionClient = collector.CreateHttpClient("extraction", extractionTransport);
        using var unusedRetrievalClient = collector.CreateHttpClient("retrieval", new ScriptedHandler((_, _) =>
            throw new InvalidOperationException("Not called")));
        using var unusedEvalClient = collector.CreateHttpClient("evaluation", new ScriptedHandler((_, _) =>
            throw new InvalidOperationException("Not called")));

        var runner = new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(
                extractionClient,
                OpenAiTestKey,
                new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20)),
            new OpenAiRetrievalItemGenerator(
                unusedRetrievalClient,
                OpenAiTestKey,
                new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20)),
            new OpenAiAnswerEvaluator(
                unusedEvalClient,
                OpenAiTestKey,
                new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20)),
            LunaExperimentArm.None,
            BenchmarkProviderSelection.Default,
            collector,
            clock,
            ValidCommitSha);

        var report = await runner.RunV2Async(BenchmarkWorkflowSelection.Extraction, CancellationToken.None);
        Assert.Equal(4, extractionCaseIndex);
        var telemetry = Assert.IsType<BenchmarkRunTelemetry>(report.Telemetry);
        var wf = Assert.Single(telemetry.Workflows);

        // Denominators and separate failure counts.
        Assert.Equal(5, wf.PlannedCaseCount);
        Assert.Equal(5, wf.ExecutedCaseCount);
        Assert.Equal(0, wf.MissingCaseCount);
        Assert.Equal(2, wf.CompletedWithoutProviderFailureCount); // Case 0 and Case 4 completed provider call.
        Assert.Equal(1, wf.PassedCaseCount);
        Assert.Equal(4, wf.FailedCaseCount);
        Assert.Equal(0, wf.ValidationFailureCount);
        Assert.Equal(1, wf.ProvenanceFailureCount); // Case 4 InvalidEvidence
        Assert.Equal(1, wf.ProviderFailureCount);   // Case 3 exhausted retries
        Assert.Equal(1, wf.RefusalFailureCount);    // Case 1 refusal
        Assert.Equal(1, wf.TimeoutFailureCount);    // Case 2 timeout
        Assert.Equal(0, wf.ScorerFailureCount);

        // Case 0: Succeeded after retry with summed multi-attempt usage (30 + 170 = 200 input; 0 + 80 = 80 output).
        var case0 = telemetry.Cases[0];
        Assert.Equal(BenchmarkCaseExecutionStatus.Passed, case0.Status);
        Assert.Equal(2, case0.AttemptCount);
        Assert.Equal(1, case0.RetryCount);
        Assert.True(case0.SucceededAfterRetry);
        Assert.False(case0.FailedAfterRetries);
        Assert.True(case0.Attempts[0].RetriedAfterAttempt);
        Assert.False(case0.Attempts[1].RetriedAfterAttempt);
        Assert.Equal(40d, case0.Attempts[0].LatencyMs);
        Assert.Equal(110d, case0.Attempts[1].LatencyMs);
        Assert.Equal(150d, case0.TotalLatencyMs);
        Assert.True(case0.Usage.IsComplete);
        Assert.Equal(200, case0.Usage.InputTokens);
        Assert.Equal(80, case0.Usage.OutputTokens);
        Assert.Equal(50, case0.Usage.CachedInputTokens);
        Assert.Equal(20, case0.Usage.ReasoningOutputTokens);

        // Case 1: Refusal preserves usage (90 in, 10 out) and classifies solely as Refusal.
        var case1 = telemetry.Cases[1];
        Assert.Equal([BenchmarkFailureClassification.Refusal], case1.FailureClassifications);
        Assert.Equal(90, case1.Usage.InputTokens);
        Assert.Equal(10, case1.Usage.OutputTokens);
        Assert.True(case1.Usage.IsComplete);

        // Case 2: Timeout has unknown usage and classifies solely as Timeout.
        var case2 = telemetry.Cases[2];
        Assert.Equal([BenchmarkFailureClassification.Timeout], case2.FailureClassifications);
        Assert.Null(case2.Usage.InputTokens);
        Assert.False(case2.Usage.IsComplete);
        Assert.Equal(BenchmarkUsageCompleteness.UnknownNoUsageReported, case2.Usage.CompletenessStatus);

        // Case 3: Failed after 2 retries (3 attempts), partial usage (only attempt 3 reported 50/5).
        var case3 = telemetry.Cases[3];
        Assert.Equal(3, case3.AttemptCount);
        Assert.Equal(2, case3.RetryCount);
        Assert.True(case3.FailedAfterRetries);
        Assert.False(case3.Usage.IsComplete);
        Assert.Equal(BenchmarkUsageCompleteness.IncompleteMissingAttemptUsage, case3.Usage.CompletenessStatus);
        Assert.Equal(1, case3.Usage.AttemptsWithCompleteCoreUsage);
        Assert.Equal(2, case3.Usage.AttemptsMissingCoreUsage);
        Assert.Equal(50, case3.Usage.InputTokens);
        Assert.Equal(5, case3.Usage.OutputTokens);

        // Workflow-level usage is visibly incomplete because Cases 2 & 3 have missing attempt usage!
        Assert.False(wf.Usage.IsComplete);
        Assert.Equal(BenchmarkUsageCompleteness.IncompleteMissingAttemptUsage, wf.Usage.CompletenessStatus);
        Assert.Equal(8, wf.TotalAttempts);
        Assert.Equal(3, wf.TotalRetries);
        Assert.Equal(1, wf.CasesSucceededAfterRetry);
        Assert.Equal(1, wf.CasesFailedAfterRetries);

        // Latency distributions have all 5 cases and all 8 attempts measured deterministically.
        Assert.Equal(5, wf.CaseLatency.SampleCount);
        Assert.Equal(0, wf.CaseLatency.MissingCount);
        Assert.Equal(60d, wf.CaseLatency.MinMs);
        Assert.Equal(20_000d, wf.CaseLatency.MaxMs);
        Assert.Equal(8, wf.AttemptLatency.SampleCount);
        Assert.Equal(0, wf.AttemptLatency.MissingCount);
        Assert.Equal(25d, wf.AttemptLatency.MinMs);

        // Verify Validation, Scorer, and RubricOrAdjudication failure buckets are also counted separately.
        var evalTaxonomy = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes:
            [
                new BenchmarkV2CaseOutcome(
                    AnswerEvaluationBenchmarkV2.Cases[0].Id,
                    "evaluation",
                    false,
                    [BenchmarkV2ResultCode.ContractValidationFailure],
                    [BenchmarkV2OutcomeCategory.ValidationFailure],
                    1),
                new BenchmarkV2CaseOutcome(
                    AnswerEvaluationBenchmarkV2.Cases[1].Id,
                    "evaluation",
                    false,
                    [BenchmarkV2ResultCode.ScoringFailure],
                    [BenchmarkV2OutcomeCategory.ScoringFailure],
                    1),
                new BenchmarkV2CaseOutcome(
                    AnswerEvaluationBenchmarkV2.Cases[2].Id,
                    "evaluation",
                    false,
                    [BenchmarkV2ResultCode.RubricDisagreement],
                    [BenchmarkV2OutcomeCategory.AdjudicationOutcome],
                    1)
            ],
            selection: BenchmarkWorkflowSelection.Evaluation,
            providerSelection: BenchmarkProviderSelection.AnthropicHaiku55);
        var evalSummary = Assert.Single(evalTaxonomy.Workflows);
        Assert.Equal(6, evalSummary.PlannedCaseCount);
        Assert.Equal(3, evalSummary.ExecutedCaseCount);
        Assert.Equal(3, evalSummary.MissingCaseCount);
        Assert.Equal(1, evalSummary.ValidationFailureCount);
        Assert.Equal(1, evalSummary.ScorerFailureCount);
        Assert.Equal(1, evalSummary.RubricOrAdjudicationFailureCount);
        Assert.Equal(0, evalSummary.ProvenanceFailureCount);
        Assert.Equal(0, evalSummary.ProviderFailureCount);
        Assert.Equal(0, evalSummary.RefusalFailureCount);
        Assert.Equal(0, evalSummary.TimeoutFailureCount);
    }

    [Fact]
    public void CostEstimatorComputesExactAndRoundedEstimatesWithCacheReasoningTierMultiplierAndMissingFlags()
    {
        // Build synthetic telemetry with OpenAI cached/reasoning tokens, a long-context attempt, and a timed-out attempt.
        var case1Attempt1 = new BenchmarkAttemptTelemetry(
            AttemptNumber: 1,
            IsRetry: false,
            RetriedAfterAttempt: true,
            RequestedProvider: "openai",
            RequestedModel: "gpt-6-luna",
            ReturnedModel: "gpt-6-luna-2026-11-18",
            ModelSnapshot: "gpt-6-luna-2026-11-18",
            SnapshotStatus: BenchmarkSnapshotStatus.DatedSnapshot,
            StartedAtUtc: null,
            CompletedAtUtc: null,
            LatencyMs: 50,
            HttpStatusCode: 200,
            Outcome: BenchmarkAttemptOutcome.Succeeded,
            DiagnosticCode: null,
            Usage: new BenchmarkDetailedTokenUsage(
                InputTokens: 17,
                UncachedInputTokens: 10,
                CachedInputTokens: 7,
                CacheCreationInputTokens: null,
                OutputTokens: 9,
                ReasoningOutputTokens: 4,
                TotalTokens: 26));

        // 10 uncached * $0.10/M = $0.0000010
        // 7 cached * $0.01/M    = $0.00000007
        // 9 output * $0.50/M    = $0.0000045 (includes 4 reasoning = $0.0000020 informational subcomponent)
        // Attempt exact = $0.00000557 -> 6-decimal MidpointRounding.AwayFromZero = $0.000006!
        var lunaCard = new BenchmarkRateCard(
            ProviderIdentifier: "openai",
            ModelIdentifier: "gpt-6-luna",
            EffectiveDate: new DateOnly(2026, 11, 16),
            SourceKind: BenchmarkRateSourceKind.OfficialPublishedPricing,
            InputUsdPerMillionTokens: 0.10m,
            OutputUsdPerMillionTokens: 0.50m,
            SourceReference: "openai-pricing-2026-11-16",
            CachedInputUsdPerMillionTokens: 0.01m,
            ReasoningBillingMode: BenchmarkReasoningBillingMode.IncludedInOutputTokens,
            StandardTierMaxInputTokens: 272_000);

        var singleEst = BenchmarkCostEstimator.EstimateAttempt(case1Attempt1, lunaCard, roundingDecimals: 6);
        Assert.True(singleEst.IsComplete);
        Assert.Equal("standard", singleEst.AppliedPricingTier);
        Assert.Equal(0.00000557m, singleEst.ExactEstimatedUsd);
        Assert.Equal(0.000006m, singleEst.RoundedEstimatedUsd);
        Assert.Equal(0.0000010m, singleEst.UncachedInputUsd);
        Assert.Equal(0.00000007m, singleEst.CachedInputUsd);
        Assert.Equal(0.0000045m, singleEst.OutputUsd);
        Assert.Equal(0.0000020m, singleEst.ReasoningIncludedSubcomponentUsd);
        Assert.Null(singleEst.ReasoningSeparateUsd);

        // Two identical attempts of $0.00000557 sum BEFORE rounding: 2 * 0.00000557 = 0.00001114 -> rounds to 0.000011 (NOT 2 * 0.000006 = 0.000012!).
        var baseTelemetry = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes:
            [
                new BenchmarkV2CaseOutcome("case-v2-extraction-01", "extraction", true, [], [], 2)
            ],
            selection: BenchmarkWorkflowSelection.Extraction,
            providerSelection: BenchmarkProviderSelection.Default,
            sourceRevision: ValidCommitSha);
        var customizedCase = baseTelemetry.Cases[0] with
        {
            AttemptCount = 2,
            RetryCount = 1,
            Attempts = [case1Attempt1, case1Attempt1 with { AttemptNumber = 2, IsRetry = true, RetriedAfterAttempt = false }]
        };
        var runWithMissingPlannedCases = baseTelemetry with
        {
            Cases = [customizedCase, .. baseTelemetry.Cases.Skip(1)]
        };

        var partialRunEstimate = BenchmarkCostEstimator.EstimateRun(runWithMissingPlannedCases, lunaCard, roundingDecimals: 6);
        Assert.True(partialRunEstimate.IsEstimated);
        Assert.False(partialRunEstimate.IsBilledCost);
        Assert.False(partialRunEstimate.IsComplete); // 4 of 5 extraction cases are Missing!
        Assert.Contains("missing_planned_cases", partialRunEstimate.MissingComponents);
        Assert.Equal(0.00001114m, partialRunEstimate.Cases[0].ExactEstimatedUsd);
        Assert.Equal(0.000011m, partialRunEstimate.Cases[0].RoundedEstimatedUsd);

        // Anthropic Haiku rate card with cache creation, cache read, 100k standard tier, and 1.1x US inference multiplier.
        var haikuCardWithoutLongTier = new BenchmarkRateCard(
            ProviderIdentifier: "anthropic",
            ModelIdentifier: "claude-haiku-5-5",
            EffectiveDate: new DateOnly(2026, 11, 16),
            SourceKind: BenchmarkRateSourceKind.OwnerSupplied,
            InputUsdPerMillionTokens: 0.10m,
            OutputUsdPerMillionTokens: 0.50m,
            SourceReference: "owner-supplied-2026-11-16",
            CachedInputUsdPerMillionTokens: 0.01m,
            CacheCreationInputUsdPerMillionTokens: 0.125m,
            StandardTierMaxInputTokens: 100_000,
            InferenceMultiplier: 1.1m);

        var haikuAttemptStandard = new BenchmarkAttemptTelemetry(
            AttemptNumber: 1,
            IsRetry: false,
            RetriedAfterAttempt: false,
            RequestedProvider: "anthropic",
            RequestedModel: "claude-haiku-5-5",
            ReturnedModel: "claude-haiku-5-5",
            ModelSnapshot: "unknown",
            SnapshotStatus: BenchmarkSnapshotStatus.UndatedModelIdentifier,
            StartedAtUtc: null,
            CompletedAtUtc: null,
            LatencyMs: 80,
            HttpStatusCode: 200,
            Outcome: BenchmarkAttemptOutcome.Succeeded,
            DiagnosticCode: null,
            Usage: new BenchmarkDetailedTokenUsage(
                InputTokens: 1_300,
                UncachedInputTokens: 1_000,
                CachedInputTokens: 200,
                CacheCreationInputTokens: 100,
                OutputTokens: 400,
                ReasoningOutputTokens: null,
                TotalTokens: 1_700));

        // Base before 1.1x: uncached = 1000 * 0.10/M = 0.0001; cached = 200 * 0.01/M = 0.000002; cacheCreate = 100 * 0.125/M = 0.0000125; output = 400 * 0.50/M = 0.0002 -> sum = 0.0003145 * 1.1 = 0.00034595
        var haikuStandardEst = BenchmarkCostEstimator.EstimateAttempt(haikuAttemptStandard, haikuCardWithoutLongTier, 6);
        Assert.True(haikuStandardEst.IsComplete);
        Assert.Equal(0.00034595m, haikuStandardEst.ExactEstimatedUsd);
        Assert.Equal(0.000346m, haikuStandardEst.RoundedEstimatedUsd);
        Assert.Contains("unreported_reasoning_token_breakdown", haikuStandardEst.UnreportedSubcomponents);

        // Long-context attempt (>100,000 input tokens) fails closed as incomplete when long-context rates are missing, and succeeds when supplied!
        var haikuLongAttempt = haikuAttemptStandard with
        {
            Usage = haikuAttemptStandard.Usage! with
            {
                InputTokens = 120_000,
                UncachedInputTokens = 120_000,
                CachedInputTokens = 0,
                CacheCreationInputTokens = 0,
                OutputTokens = 1_000,
                TotalTokens = 121_000
            }
        };
        var missingLongTierEst = BenchmarkCostEstimator.EstimateAttempt(haikuLongAttempt, haikuCardWithoutLongTier, 6);
        Assert.False(missingLongTierEst.IsComplete);
        Assert.Equal("long_context", missingLongTierEst.AppliedPricingTier);
        Assert.Contains("missing_long_context_tier_rate", missingLongTierEst.MissingComponents);
        Assert.Null(missingLongTierEst.ExactEstimatedUsd);

        var haikuCardWithLongTier = haikuCardWithoutLongTier with
        {
            LongContextInputUsdPerMillionTokens = 0.20m,
            LongContextOutputUsdPerMillionTokens = 1.00m
        };
        var pricedLongTierEst = BenchmarkCostEstimator.EstimateAttempt(haikuLongAttempt, haikuCardWithLongTier, 6);
        Assert.True(pricedLongTierEst.IsComplete);
        // (120,000 * 0.20/M + 1,000 * 1.00/M) * 1.1 = (0.024 + 0.001) * 1.1 = 0.0275
        Assert.Equal(0.0275m, pricedLongTierEst.ExactEstimatedUsd);

        // Timed-out attempt with no reported usage produces null cost (never $0.00) and marks missing_attempt_usage.
        var timeoutAttempt = haikuAttemptStandard with { Usage = null, Outcome = BenchmarkAttemptOutcome.Timeout };
        var timeoutEst = BenchmarkCostEstimator.EstimateAttempt(timeoutAttempt, haikuCardWithLongTier, 6);
        Assert.False(timeoutEst.IsComplete);
        Assert.Null(timeoutEst.ExactEstimatedUsd);
        Assert.Contains("missing_attempt_usage", timeoutEst.MissingComponents);
    }

    [Fact]
    public void ComparisonEngineAlignsOutOfOrderAndMissingCasesComputesIntervalsAndDetectsParityMismatches()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 20, 0, 0, TimeSpan.Zero));
        var extractionIds = SyntheticExtractionBenchmarkV2.Cases.Select(c => c.Id).ToArray();

        // Repeat 1: Luna passes cases 0,1,2,3 and fails 4; Haiku passes 0, fails 1,2,3, and case 4 is Missing (interrupted)!
        // Also supply Haiku's executed cases in reverse order to verify strict ID alignment rather than positional zipping.
        var lunaR1 = BuildExtractionTelemetry(
            BenchmarkProviderSelection.Default,
            repeatIndex: 1,
            statuses:
            [
                (extractionIds[0], true),
                (extractionIds[1], true),
                (extractionIds[2], true),
                (extractionIds[3], true),
                (extractionIds[4], false)
            ]);
        var haikuR1 = BuildExtractionTelemetry(
            BenchmarkProviderSelection.AnthropicHaiku55,
            repeatIndex: 1,
            statuses:
            [
                (extractionIds[3], false),
                (extractionIds[2], false),
                (extractionIds[1], false),
                (extractionIds[0], true)
                // extractionIds[4] omitted -> Missing!
            ]);

        var singleRepeatReport = BenchmarkComparisonEngine.Compare(
            lunaR1,
            haikuR1,
            new BenchmarkComparisonOptions(
                ExtractionImprovementMargin: 0.05,
                TimeProvider: clock));

        var wf = Assert.Single(Assert.Single(singleRepeatReport.Arms).Workflows);
        Assert.Equal(5, wf.Statistics.PlannedPairs);
        Assert.Equal(4, wf.Statistics.CompletePairs);
        Assert.Equal(1, wf.Statistics.MissingPairs);
        Assert.Equal(0, wf.Statistics.MissingLeftPairs);
        Assert.Equal(1, wf.Statistics.MissingRightPairs);

        // Paired outcomes aligned in canonical fixture order:
        // Case 0: BothPass (0); Cases 1,2,3: LeftOnlyPass (+1); Case 4: IncompleteMissing (null).
        Assert.Equal(extractionIds, wf.PairedCases.Select(p => p.CaseId).ToArray());
        Assert.Equal(BenchmarkPairedCaseStatus.BothPass, wf.PairedCases[0].PairStatus);
        Assert.Equal(BenchmarkPairedCaseStatus.LeftOnlyPass, wf.PairedCases[1].PairStatus);
        Assert.Equal(BenchmarkPairedCaseStatus.IncompleteMissing, wf.PairedCases[4].PairStatus);
        Assert.Equal(3, wf.WinTieLoss.LeftWins);
        Assert.Equal(1, wf.WinTieLoss.Ties);
        Assert.Equal(0, wf.WinTieLoss.RightWins);

        // Complete-pair mean = (0 + 1 + 1 + 1) / 4 = 0.75.
        // Worst-case lower (assigning -1 to missing case 4) = (0 + 1 + 1 + 1 - 1) / 5 = 0.4.
        // Worst-case upper (assigning +1 to missing case 4) = (0 + 1 + 1 + 1 + 1) / 5 = 0.8.
        Assert.Equal(0.75, wf.Statistics.CaseWeightedMeanDifference);
        Assert.Equal(0.4, wf.Statistics.WorstCaseMissingLowerBound);
        Assert.Equal(0.8, wf.Statistics.WorstCaseMissingUpperBound);
        Assert.Equal("inconclusive", wf.Statistics.ScreeningDecision);

        // Verify Clopper-Pearson conservative 95% interval properties on complete repeat (5 wins, 0 losses, n = 5):
        var (low5, high5) = BenchmarkComparisonEngine.ComputeConservativePairedDifferenceInterval(5, 0, 5);
        Assert.InRange(low5, -0.1675, -0.1674);
        Assert.Equal(1.0, high5);

        // Multi-repeat test (2 complete repeats) produces deterministic case-cluster bootstrap interval.
        var lunaR2 = BuildExtractionTelemetry(
            BenchmarkProviderSelection.Default,
            repeatIndex: 2,
            statuses: extractionIds.Select(id => (id, true)).ToArray());
        var haikuR2 = BuildExtractionTelemetry(
            BenchmarkProviderSelection.AnthropicHaiku55,
            repeatIndex: 2,
            statuses: extractionIds.Select(id => (id, false)).ToArray());
        var haikuR1Complete = BuildExtractionTelemetry(
            BenchmarkProviderSelection.AnthropicHaiku55,
            repeatIndex: 1,
            statuses: extractionIds.Select((id, idx) => (id, idx == 0)).ToArray());

        var multiRepeat = BenchmarkComparisonEngine.Compare(
            [lunaR1, lunaR2],
            [haikuR1Complete, haikuR2],
            new BenchmarkComparisonOptions(PlannedRepeats: 2, TimeProvider: clock));
        var multiStats = Assert.Single(Assert.Single(multiRepeat.Arms).Workflows).Statistics;
        Assert.Equal(10, multiStats.CompletePairs);
        Assert.Equal(0, multiStats.MissingPairs);
        Assert.NotNull(multiStats.CaseClusterBootstrap95);
        Assert.True(multiStats.CaseClusterBootstrap95!.IsDescriptiveSmallSample);
        Assert.Equal(2, multiStats.PerRepeatIntervals.Count);
        Assert.All(multiStats.PerRepeatIntervals, r => Assert.NotNull(r.ConservativeLower95));

        // Parity mismatch detection when promptHash or datasetHash is tampered.
        var tamperedHaiku = haikuR1Complete with
        {
            Workflows =
            [
                haikuR1Complete.Workflows[0] with
                {
                    DatasetHash = new string('a', 64),
                    PromptHash = new string('b', 64)
                }
            ]
        };
        var mismatched = BenchmarkComparisonEngine.Compare(lunaR1, tamperedHaiku, new BenchmarkComparisonOptions(TimeProvider: clock));
        Assert.False(mismatched.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Equal("unmatched_incompatible_runs", mismatched.EnvelopeAndParity.ComparisonClassification);
        Assert.Contains("dataset_hash_mismatch", mismatched.EnvelopeAndParity.ParityMismatches);
        Assert.Contains("prompt_hash_mismatch", mismatched.EnvelopeAndParity.ParityMismatches);
    }

    [Fact]
    public async Task WritersAndSerializersSanitizeAllSensitiveAndUnconstrainedStrings()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 21, 0, 0, TimeSpan.Zero));
        var lunaReport = await ExecuteFakeV2ArmAsync(
            BenchmarkProviderSelection.Default,
            LunaExperimentArm.None,
            clock,
            returnedModel: "gpt-6-luna-2026-11-18",
            attemptLatencyMs: 100,
            sourceRevision: ValidCommitSha);
        var haikuReport = await ExecuteFakeV2ArmAsync(
            BenchmarkProviderSelection.AnthropicHaiku55,
            LunaExperimentArm.None,
            clock,
            returnedModel: "claude-haiku-5-5",
            attemptLatencyMs: 90,
            sourceRevision: ValidCommitSha);

        const string leakedSource = "Secret user learning note that must never appear";
        const string leakedAnswer = "Learner private free-response answer";
        const string leakedPrompt = "Injected system prompt instruction text";
        const string leakedModelProse = "Raw model explanation prose";

        // Poison telemetry fields with sensitive/unsafe values before serializing and writing!
        var poisonedCase = lunaReport.Telemetry!.Cases[0] with
        {
            CaseId = leakedSource,
            ReturnedModel = $"gpt-6-luna/{OpenAiTestKey}",
            ModelSnapshot = $"gpt-6-luna/{SensitiveRequestId}",
            PromptVersion = leakedPrompt,
            DatasetHash = leakedAnswer,
            TotalLatencyMs = double.PositiveInfinity,
            Diagnostics =
            [
                new BenchmarkDiagnostic("1", BenchmarkDiagnosticStage.ProviderResponse, BenchmarkDiagnosticCategory.ProviderFailure, SensitiveErrorText, leakedModelProse)
            ],
            Attempts =
            [
                lunaReport.Telemetry.Cases[0].Attempts[0] with
                {
                    ReturnedModel = OpenAiTestKey,
                    DiagnosticCode = SensitiveErrorText,
                    LatencyMs = -999,
                    Usage = new BenchmarkDetailedTokenUsage(-50, 99_999_999, -1, null, 25, null, -25)
                }
            ]
        };
        var poisonedTelemetry = lunaReport.Telemetry with
        {
            SourceRevision = $"dirty-{AnthropicTestKey}",
            Cases = [poisonedCase, .. lunaReport.Telemetry.Cases.Skip(1)]
        };

        var serializedTelemetry = BenchmarkTelemetrySerializer.Serialize(poisonedTelemetry);
        Assert.True(BenchmarkTelemetrySerializer.TryDeserialize(
            BenchmarkTelemetrySerializer.LinePrefix + serializedTelemetry,
            out var roundTripped));
        Assert.NotNull(roundTripped);
        Assert.Equal("unknown", roundTripped!.SourceRevision);
        Assert.Equal("unknown", roundTripped.Cases[0].CaseId);
        Assert.Equal("unknown", roundTripped.Cases[0].ReturnedModel);
        Assert.Equal("unknown", roundTripped.Cases[0].ModelSnapshot);
        Assert.Empty(roundTripped.Cases[0].Diagnostics);
        Assert.Null(roundTripped.Cases[0].Attempts[0].DiagnosticCode);
        Assert.Null(roundTripped.Cases[0].Attempts[0].Usage!.InputTokens);
        Assert.Equal(25, roundTripped.Cases[0].Attempts[0].Usage!.OutputTokens);

        using var v2Out = new StringWriter();
        BenchmarkV2ReportWriter.Write(lunaReport with { Telemetry = poisonedTelemetry }, v2Out);

        var lunaCard = new BenchmarkRateCard(
            "openai",
            "gpt-6-luna",
            new DateOnly(2026, 11, 16),
            BenchmarkRateSourceKind.OfficialPublishedPricing,
            0.10m,
            0.50m,
            SourceReference: "openai-pricing-2026-11-16",
            CachedInputUsdPerMillionTokens: 0.01m);
        var comparison = BenchmarkComparisonEngine.Compare(
            poisonedTelemetry,
            haikuReport.Telemetry!,
            new BenchmarkComparisonOptions(
                RateCards: [lunaCard], // Haiku rate card intentionally omitted to verify partial provider cost summary too!
                TimeProvider: clock));

        var poisonedComparison = comparison with
        {
            EnvelopeAndParity = comparison.EnvelopeAndParity with
            {
                ComparisonClassification = SensitiveErrorText,
                ParityMismatches = ["dataset_hash_mismatch", leakedPrompt],
                SettingDifferences =
                [
                    .. comparison.EnvelopeAndParity.SettingDifferences,
                    new BenchmarkSettingDifference(leakedSource, OpenAiTestKey, AnthropicTestKey, leakedModelProse)
                ],
                MissingOrUnknownMetadata = [.. comparison.EnvelopeAndParity.MissingOrUnknownMetadata, SensitiveRequestId]
            },
            EstimatedCosts = comparison.EstimatedCosts! with
            {
                Left = comparison.EstimatedCosts.Left with
                {
                    MissingComponents = [.. comparison.EstimatedCosts.Left.MissingComponents, leakedAnswer]
                }
            }
        };

        using var compOut = new StringWriter();
        BenchmarkComparisonReportWriter.Write(poisonedComparison, compOut);

        var combinedLogs = serializedTelemetry + "\n" + v2Out + "\n" + compOut;
        foreach (var forbidden in new[]
                 {
                     OpenAiTestKey,
                     AnthropicTestKey,
                     SensitiveRequestId,
                     SensitiveErrorText,
                     leakedSource,
                     leakedAnswer,
                     leakedPrompt,
                     leakedModelProse,
                     SyntheticExtractionBenchmarkV2.Cases[0].Source,
                     RetrievalGenerationBenchmarkV2.Cases[0].Request.OriginalContent,
                     AnswerEvaluationBenchmarkV2.Cases[0].Input.Prompt,
                     AnswerEvaluationBenchmarkV2.Cases[0].Input.Answer
                 })
        {
            Assert.DoesNotContain(forbidden, combinedLogs, StringComparison.Ordinal);
        }

        Assert.Contains("comparison_v1=", compOut.ToString(), StringComparison.Ordinal);
        Assert.Contains("comparison_workflow_v1 arm=baseline workflow=extraction", compOut.ToString(), StringComparison.Ordinal);
        Assert.Contains("estimated_cost_v1=", compOut.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"missing_rate_card\"", compOut.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HistoricalV1V2AndHoldoutFingerprintsAndCliSafeguardsRemainUnchanged()
    {
        // V1 pinned hashes.
        var v1Manifest = BenchmarkRunManifestFactory.Create(new BenchmarkReport([], [], false));
        Assert.Equal("1", v1Manifest.ManifestVersion);
        Assert.Equal("c9636611a38fae050ba73bf19cb4f9e9d77c9bcc308e7f86e4600487c69afdff", v1Manifest.DatasetHash);
        Assert.Equal("ea848662047c4a20b0a27fa45e014898232b8d5ada734175aa743f8da591a8af", v1Manifest.RubricHash);
        Assert.Equal("9bbb4892a67835fcd7582ec572741fa1d28d89ac2688d5a607706880ae610de2", v1Manifest.ScorerHash);

        // V2 pinned dataset, rubric, and LF scorer hashes across all 3 workflows.
        var v2Outcomes = SyntheticExtractionBenchmarkV2.Cases
            .Select(c => new BenchmarkV2CaseOutcome(c.Id, "extraction", true, [], [], 1))
            .Concat(RetrievalGenerationBenchmarkV2.Cases.Select(c => new BenchmarkV2CaseOutcome(c.Id, "retrieval", true, [], [], 1)))
            .Concat(AnswerEvaluationBenchmarkV2.Cases.Select(c => new BenchmarkV2CaseOutcome(c.Id, "evaluation", true, [], [], 1)))
            .ToArray();
        var v2Manifest = BenchmarkV2RunManifestFactory.Create(v2Outcomes);
        Assert.Equal("2", v2Manifest.ManifestVersion);
        Assert.Equal(64, v2Manifest.Workflows[0].DatasetHash.Length);
        Assert.Equal("9861d43fac965a9c42f39a97f43d6adfd65256f97bbacea83f21b972919ca86c", v2Manifest.Workflows[0].DatasetHash);
        Assert.Equal("66399a1baedef63ca323d44d59c651ba75b89f60cc84bfdbf3473fbbfc911a3f", v2Manifest.Workflows[0].RubricHash);
        Assert.Equal("d6ca13f28f7669b819b6eaa7422b6c92baf8763731789349718c89b4baf2621b", v2Manifest.Workflows[0].ScorerHash);

        Assert.Equal("45437ff4e6abe027c51e9a035e429664846d7164925951879220bac9549e2d6c", v2Manifest.Workflows[1].DatasetHash);
        Assert.Equal("a7f1e28c0506cf4ed2e78a403a12d1b4f1f3a5cee6b35d3f40edfe39b644d21c", v2Manifest.Workflows[1].RubricHash);
        Assert.Equal("d659821a975502042c3ecb745e0ea575a90431dda281c33046f3db931788eb61", v2Manifest.Workflows[1].ScorerHash);

        Assert.Equal("2e9f1a03936f9fe3ec40eb7897790354f9e585f6dd94a63356461cc8c9b3809a", v2Manifest.Workflows[2].DatasetHash);
        Assert.Equal("7ce8b0ee41ac7e4e5681eff09a8b30263790390496d9ecb547fc0da7fd306fc3", v2Manifest.Workflows[2].RubricHash);
        Assert.Equal("54a71f949395a78fdc54bd86df62c3e81f4aa7bd48e76c3647d18f3274a9468b", v2Manifest.Workflows[2].ScorerHash);

        // CLI preflight accepts valid --source-revision and rejects invalid --source-revision without credentials or spend inputs.
        var outWriter = new StringWriter();
        var errWriter = new StringWriter();
        Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
            ["--mode", "preflight", "--benchmark-version", "v2", "--source-revision", ValidCommitSha],
            outWriter,
            errWriter,
            _ => null));
        Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
            ["--mode", "preflight", "--benchmark-version", "v2", "--source-revision", "not-a-hex-sha!"],
            new StringWriter(),
            errWriter,
            _ => null));
    }

    [Fact]
    public void SeparateReasoningBillingAndRateCardValidationWorkAsExpected()
    {
        var separateCard = new BenchmarkRateCard(
            ProviderIdentifier: "openai",
            ModelIdentifier: "gpt-6-luna",
            EffectiveDate: new DateOnly(2026, 11, 28),
            SourceKind: BenchmarkRateSourceKind.OwnerSupplied,
            InputUsdPerMillionTokens: 0.10m,
            OutputUsdPerMillionTokens: 0.50m,
            SourceReference: "owner-rate-card",
            ReasoningBillingMode: BenchmarkReasoningBillingMode.SeparateFromOutputTokens,
            ReasoningOutputUsdPerMillionTokens: 2.00m);

        var attemptWithReasoning = new BenchmarkAttemptTelemetry(
            AttemptNumber: 1,
            IsRetry: false,
            RetriedAfterAttempt: false,
            RequestedProvider: "openai",
            RequestedModel: "gpt-6-luna",
            ReturnedModel: "gpt-6-luna-2026-11-18",
            ModelSnapshot: "gpt-6-luna-2026-11-18",
            SnapshotStatus: BenchmarkSnapshotStatus.DatedSnapshot,
            StartedAtUtc: null,
            CompletedAtUtc: null,
            LatencyMs: 75,
            HttpStatusCode: 200,
            Outcome: BenchmarkAttemptOutcome.Succeeded,
            DiagnosticCode: null,
            Usage: new BenchmarkDetailedTokenUsage(1_000, 1_000, 0, null, 200, 50, 1_200));

        // 1000 * 0.10/M + 200 * 0.50/M + 50 * 2.00/M = 0.0001 + 0.0001 + 0.0001 = 0.0003
        var complete = BenchmarkCostEstimator.EstimateAttempt(attemptWithReasoning, separateCard);
        Assert.True(complete.IsComplete);
        Assert.Null(complete.ReasoningIncludedSubcomponentUsd);
        Assert.Equal(0.0001m, complete.ReasoningSeparateUsd);
        Assert.Equal(0.0003m, complete.ExactEstimatedUsd);

        var missingReasoningUsage = attemptWithReasoning with
        {
            Usage = attemptWithReasoning.Usage! with { ReasoningOutputTokens = null }
        };
        var partialUsage = BenchmarkCostEstimator.EstimateAttempt(missingReasoningUsage, separateCard);
        Assert.False(partialUsage.IsComplete);
        Assert.Contains("missing_reasoning_token_usage", partialUsage.MissingComponents);
        Assert.Equal(0.0002m, partialUsage.ExactEstimatedUsd);

        var cardMissingRate = separateCard with { ReasoningOutputUsdPerMillionTokens = null };
        var partialRate = BenchmarkCostEstimator.EstimateAttempt(attemptWithReasoning, cardMissingRate);
        Assert.False(partialRate.IsComplete);
        Assert.Contains("missing_reasoning_output_rate", partialRate.MissingComponents);

        Assert.Throws<ArgumentException>(() => (separateCard with { EffectiveDate = default }).Validate());
        Assert.Throws<ArgumentException>(() => (separateCard with { ProviderIdentifier = "unknown" }).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (separateCard with { InputUsdPerMillionTokens = -0.01m }).Validate());
        Assert.Throws<ArgumentException>(() => (separateCard with { SourceReference = "unsafe/ref with spaces" }).Validate());

        var anthropicTelemetry = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes: [],
            selection: BenchmarkWorkflowSelection.Extraction,
            providerSelection: BenchmarkProviderSelection.AnthropicHaiku55);
        Assert.Throws<ArgumentException>(() => BenchmarkCostEstimator.EstimateRun(anthropicTelemetry, separateCard));
    }

    [Fact]
    public async Task InterruptedRunBuildsPartialTelemetryAndV1RunsPreserveCompatWithTelemetry()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 22, 0, 0, TimeSpan.Zero));
        using var cts = new CancellationTokenSource();
        var collector = new BenchmarkTelemetryCollector(
            clock,
            BenchmarkProviderSelection.Default,
            LunaExperimentArm.None,
            ValidCommitSha);

        var calls = 0;
        using var extClient = collector.CreateHttpClient("extraction", new ScriptedHandler((_, _) =>
        {
            clock.AdvanceMilliseconds(50);
            var index = calls++;
            if (index >= 2)
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            }

            var json = JsonSerializer.Serialize(SyntheticExtractionBenchmarkV2.Cases[index].Output, JsonOptions);
            return Task.FromResult(WrapProviderSuccess(false, "gpt-6-luna-2026-11-18", json));
        }));
        using var unusedClient = collector.CreateHttpClient("retrieval", new ScriptedHandler((_, _) =>
            throw new InvalidOperationException("Not called")));

        var runner = new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(
                extClient,
                OpenAiTestKey,
                new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20)),
            new OpenAiRetrievalItemGenerator(
                unusedClient,
                OpenAiTestKey,
                new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20)),
            new OpenAiAnswerEvaluator(
                unusedClient,
                OpenAiTestKey,
                new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20)),
            LunaExperimentArm.None,
            BenchmarkProviderSelection.Default,
            collector,
            clock,
            ValidCommitSha);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunV2Async(BenchmarkWorkflowSelection.Extraction, cts.Token));

        var partial = collector.BuildPartialV2Telemetry(BenchmarkWorkflowSelection.Extraction);
        var wf = Assert.Single(partial.Workflows);
        Assert.Equal(5, wf.PlannedCaseCount);
        Assert.Equal(2, wf.ExecutedCaseCount);
        Assert.Equal(3, wf.MissingCaseCount);
        Assert.Equal(BenchmarkUsageCompleteness.IncompleteMissingCases, wf.Usage.CompletenessStatus);
        Assert.False(wf.Usage.IsComplete);
        Assert.Equal(2, wf.CaseLatency.SampleCount);
        Assert.Equal(3, wf.CaseLatency.MissingCount);

        // Also verify no_shared_arms parity mismatch when left and right have disjoint arms.
        var leftBaselineOnly = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes: [],
            selection: BenchmarkWorkflowSelection.Extraction,
            providerSelection: BenchmarkProviderSelection.Default,
            lunaExperiment: LunaExperimentArm.None);
        var rightInstructionsOnly = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes: [],
            selection: BenchmarkWorkflowSelection.Extraction,
            providerSelection: BenchmarkProviderSelection.AnthropicHaiku55,
            lunaExperiment: LunaExperimentArm.InstructionsOnly);
        var disjointArms = BenchmarkComparisonEngine.Compare(
            leftBaselineOnly,
            rightInstructionsOnly,
            new BenchmarkComparisonOptions(TimeProvider: clock));
        Assert.False(disjointArms.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Contains("no_shared_arms", disjointArms.EnvelopeAndParity.ParityMismatches);

        // Verify v1 BenchmarkRunner captures telemetry while BenchmarkReportWriter preserves unchanged v1 output without cost.
        var v1Collector = new BenchmarkTelemetryCollector(
            clock,
            BenchmarkProviderSelection.Default,
            LunaExperimentArm.None,
            ValidCommitSha);
        var v1ExtIdx = 0;
        using var v1ExtClient = v1Collector.CreateHttpClient("extraction", new ScriptedHandler((_, _) =>
        {
            clock.AdvanceMilliseconds(30);
            var testCase = SyntheticBenchmarkCases.Extraction[v1ExtIdx++];
            var expected = SyntheticBenchmarkAnswerKey.ForExtraction(testCase.Id);
            var contract = new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                expected.Concepts.Select((concept, idx) => new ExtractedConcept(
                    $"c-{idx + 1}", concept.Name, concept.Definition, null, concept.Evidence, 0.95, [])).ToArray(),
                expected.Relationships.Select(rel => new ExtractedRelationship(
                    $"c-{expected.Concepts.ToList().FindIndex(c => c.Name == rel.FromConceptName) + 1}",
                    $"c-{expected.Concepts.ToList().FindIndex(c => c.Name == rel.ToConceptName) + 1}",
                    rel.Type,
                    rel.Evidence,
                    0.95,
                    [])).ToArray());
            return Task.FromResult(WrapProviderSuccess(false, "gpt-6-luna-2026-11-18", JsonSerializer.Serialize(contract, JsonOptions)));
        }));
        var v1RetIdx = 0;
        using var v1RetClient = v1Collector.CreateHttpClient("retrieval", new ScriptedHandler(async (req, ct) =>
        {
            clock.AdvanceMilliseconds(40);
            var testCase = SyntheticBenchmarkCases.Retrieval[v1RetIdx++];
            var expectedItems = SyntheticBenchmarkAnswerKey.ForRetrieval(testCase.Id);
            var body = await req.Content!.ReadAsStringAsync(ct);
            using var reqDoc = JsonDocument.Parse(body);
            var projJson = reqDoc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
            using var proj = JsonDocument.Parse(projJson);
            var concepts = proj.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
            var rels = proj.RootElement.GetProperty("relationships").EnumerateArray().ToArray();
            var items = expectedItems.Select(expected => new
            {
                exerciseType = expected.ExerciseType,
                conceptAliases = expected.ConceptNames.Select(name =>
                    concepts.Single(c => c.GetProperty("name").GetString() == name).GetProperty("alias").GetString()).ToArray(),
                relationshipAlias = expected.RelationshipFromName is null
                    ? null
                    : rels.Single(r =>
                        concepts.Single(c => c.GetProperty("alias").GetString() == r.GetProperty("fromConceptAlias").GetString()).GetProperty("name").GetString() == expected.RelationshipFromName &&
                        concepts.Single(c => c.GetProperty("alias").GetString() == r.GetProperty("toConceptAlias").GetString()).GetProperty("name").GetString() == expected.RelationshipToName)
                        .GetProperty("alias").GetString()
            }).ToArray();
            return WrapProviderSuccess(false, "gpt-6-luna-2026-11-18", JsonSerializer.Serialize(new { version = RetrievalItemGenerationVersions.Current, items }));
        }));
        var v1EvalIdx = 0;
        using var v1EvalClient = v1Collector.CreateHttpClient("evaluation", new ScriptedHandler((_, _) =>
        {
            clock.AdvanceMilliseconds(20);
            var testCase = SyntheticBenchmarkCases.Evaluation[v1EvalIdx++];
            var expected = SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id);
            var evidence = testCase.Input.SourceEvidence[0];
            var res = new AnswerEvaluationResult(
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
            return Task.FromResult(WrapProviderSuccess(false, "gpt-6-luna-2026-11-18", JsonSerializer.Serialize(res, JsonOptions)));
        }));

        var v1Runner = new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(v1ExtClient, OpenAiTestKey, new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20)),
            new OpenAiRetrievalItemGenerator(v1RetClient, OpenAiTestKey, new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20)),
            new OpenAiAnswerEvaluator(v1EvalClient, OpenAiTestKey, new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20)),
            LunaExperimentArm.None,
            BenchmarkProviderSelection.Default,
            v1Collector,
            clock,
            ValidCommitSha);

        var v1Report = await v1Runner.RunAsync(CancellationToken.None);
        Assert.True(v1Report.Passed);
        Assert.NotNull(v1Report.Telemetry);
        Assert.Equal("1", v1Report.Telemetry!.BenchmarkVersion);
        Assert.Equal(40, v1Report.Telemetry.ExecutedCaseCount);
        Assert.Equal(0, v1Report.Telemetry.MissingCaseCount);
        Assert.Equal(1_100d, v1Report.Telemetry.TotalDurationMs);
        Assert.Equal(300d, v1Report.Telemetry.Workflows[0].CaseLatency.TotalMs);
        Assert.Equal(400d, v1Report.Telemetry.Workflows[1].CaseLatency.TotalMs);
        Assert.Equal(400d, v1Report.Telemetry.Workflows[2].CaseLatency.TotalMs);

        using var v1Writer = new StringWriter();
        BenchmarkReportWriter.Write(v1Report, v1Writer);
        Assert.DoesNotContain("costUsd", v1Writer.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("telemetry_v2_1=", v1Writer.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ZeroAttemptCostEstimationDistinguishesPreTransportRejectionsFromMissingAttemptTelemetry()
    {
        var card = new BenchmarkRateCard(
            ProviderIdentifier: "openai",
            ModelIdentifier: "gpt-6-luna",
            EffectiveDate: new DateOnly(2026, 11, 28),
            SourceKind: BenchmarkRateSourceKind.OfficialPublishedPricing,
            InputUsdPerMillionTokens: 0.10m,
            OutputUsdPerMillionTokens: 0.50m,
            SourceReference: "openai-pricing-2026-11-28");

        // Uninstrumented executed cases (AttemptCount: 0, no pre-transport diagnostic) must NOT report complete $0.00 cost.
        var uninstrumentedOutcomes = SyntheticExtractionBenchmarkV2.Cases
            .Select(c => new BenchmarkV2CaseOutcome(c.Id, "extraction", true, [], [], AttemptCount: 0))
            .ToArray();
        var uninstrumentedTelemetry = BenchmarkRunTelemetryFactory.CreateV2(
            uninstrumentedOutcomes,
            BenchmarkWorkflowSelection.Extraction,
            providerSelection: BenchmarkProviderSelection.Default,
            sourceRevision: ValidCommitSha);

        Assert.Equal(BenchmarkUsageCompleteness.NoProviderAttempts, uninstrumentedTelemetry.Usage.CompletenessStatus);
        var uninstrumentedCost = BenchmarkCostEstimator.EstimateRun(uninstrumentedTelemetry, card);
        Assert.False(uninstrumentedCost.IsComplete);
        Assert.Null(uninstrumentedCost.ExactEstimatedUsd);
        Assert.Null(uninstrumentedCost.RoundedEstimatedUsd);
        Assert.Contains("missing_attempt_usage", uninstrumentedCost.MissingComponents);
        Assert.All(uninstrumentedCost.Cases, c =>
        {
            Assert.False(c.IsComplete);
            Assert.Null(c.ExactEstimatedUsd);
            Assert.Null(c.RoundedEstimatedUsd);
            Assert.Null(c.UncachedInputUsd);
            Assert.Null(c.OutputUsd);
            Assert.Contains("missing_attempt_usage", c.MissingComponents);
        });

        // Failed case with zero attempts and non-pre-transport diagnostic (e.g. contract_violation) also stays incomplete.
        var nonPreTransportFailedTelemetry = uninstrumentedTelemetry with
        {
            Cases =
            [
                uninstrumentedTelemetry.Cases[0] with
                {
                    Status = BenchmarkCaseExecutionStatus.Failed,
                    Diagnostics = [BenchmarkDiagnosticFactory.ForAdjudicatedScoringConcern()]
                },
                .. uninstrumentedTelemetry.Cases.Skip(1)
            ]
        };
        var nonPreTransportCost = BenchmarkCostEstimator.EstimateRun(nonPreTransportFailedTelemetry, card);
        Assert.False(nonPreTransportCost.IsComplete);
        Assert.False(nonPreTransportCost.Cases[0].IsComplete);
        Assert.Contains("missing_attempt_usage", nonPreTransportCost.Cases[0].MissingComponents);

        // Confirmed pre-transport rejections (input_limit_exceeded, request_limit_exceeded, request_budget_exhausted, invalid_input)
        // genuinely sent zero provider calls and report complete $0.00 cost.
        string[] preTransportCodes =
        [
            "input_limit_exceeded",
            "request_limit_exceeded",
            "request_budget_exhausted",
            "invalid_input",
            "input_limit_exceeded"
        ];
        var preTransportCases = uninstrumentedTelemetry.Cases
            .Select((c, idx) => c with
            {
                Status = BenchmarkCaseExecutionStatus.Failed,
                FailureClassifications = [BenchmarkFailureClassification.Validation],
                V2ResultCodes = [BenchmarkV2ResultCode.ProviderFailure],
                Diagnostics = [BenchmarkDiagnosticFactory.ForProviderCode(preTransportCodes[idx])]
            })
            .ToArray();
        var preTransportTelemetry = uninstrumentedTelemetry with { Cases = preTransportCases };
        var preTransportCost = BenchmarkCostEstimator.EstimateRun(preTransportTelemetry, card);
        Assert.True(preTransportCost.IsComplete);
        Assert.Equal(0m, preTransportCost.ExactEstimatedUsd);
        Assert.Equal(0m, preTransportCost.RoundedEstimatedUsd);
        Assert.Empty(preTransportCost.MissingComponents);
    }

    [Fact]
    public void MultiRunAndPerCaseParityChecksDetectBoundsProviderIdentityAndSingleCasePromptOrSchemaDrift()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 20, 30, 0, TimeSpan.Zero));
        var extractionIds = SyntheticExtractionBenchmarkV2.Cases.Select(c => c.Id).ToArray();
        var allPass = extractionIds.Select(id => (id, true)).ToArray();

        var lunaR1 = BuildExtractionTelemetry(BenchmarkProviderSelection.Default, 1, allPass);
        var lunaR2 = BuildExtractionTelemetry(BenchmarkProviderSelection.Default, 2, allPass);
        var haikuR1 = BuildExtractionTelemetry(BenchmarkProviderSelection.AnthropicHaiku55, 1, allPass);
        var haikuR2 = BuildExtractionTelemetry(BenchmarkProviderSelection.AnthropicHaiku55, 2, allPass);

        // Drift in execution bounds on repeat 2 of leftRuns must fail closed.
        var lunaR2DifferentBounds = lunaR2 with
        {
            ProviderEnvelope = lunaR2.ProviderEnvelope with
            {
                ExecutionBounds = lunaR2.ProviderEnvelope.ExecutionBounds with { CallDeadlineSeconds = 10 }
            }
        };
        var boundsMismatch = BenchmarkComparisonEngine.Compare(
            [lunaR1, lunaR2DifferentBounds],
            [haikuR1, haikuR2],
            new BenchmarkComparisonOptions(PlannedRepeats: 2, TimeProvider: clock));
        Assert.False(boundsMismatch.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Contains("execution_bounds_mismatch", boundsMismatch.EnvelopeAndParity.ParityMismatches);

        // Drift in provider/model identity on repeat 2 of rightRuns must fail closed.
        var haikuR2DifferentProvider = haikuR2 with
        {
            ProviderEnvelope = BenchmarkFingerprintCalculator.CreateProviderEnvelope(
                BenchmarkProviderSelection.Default,
                LunaExperimentArm.None)
        };
        var identityMismatch = BenchmarkComparisonEngine.Compare(
            [lunaR1, lunaR2],
            [haikuR1, haikuR2DifferentProvider],
            new BenchmarkComparisonOptions(PlannedRepeats: 2, TimeProvider: clock));
        Assert.False(identityMismatch.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Contains("provider_identity_mismatch", identityMismatch.EnvelopeAndParity.ParityMismatches);

        // Single-case prompt hash drift on case index 2 (not case 0) must not be masked by case 0.
        var driftedPromptHash = new string('c', 64);
        var lunaWithCasePromptDrift = lunaR1 with
        {
            Cases = lunaR1.Cases
                .Select((c, i) => i == 2 ? c with { PromptHash = driftedPromptHash } : c)
                .ToArray()
        };
        var promptDriftSummary = BenchmarkRunTelemetryFactory.BuildWorkflowSummary(
            "extraction",
            BenchmarkFingerprintCalculator.BaselineArm,
            BenchmarkProviderSelection.Default,
            lunaR1.Workflows[0].DatasetVersion,
            lunaR1.Workflows[0].RubricVersion,
            lunaR1.Workflows[0].DatasetHash,
            lunaR1.Workflows[0].RubricHash,
            lunaR1.Workflows[0].ScorerHash,
            lunaR1.Workflows[0].PromptVersion,
            lunaR1.Workflows[0].PromptHash,
            lunaR1.Workflows[0].Envelope,
            lunaWithCasePromptDrift.Cases);
        Assert.Equal(BenchmarkTelemetryVersions.UnknownValue, promptDriftSummary.PromptHash);

        var promptDriftComparison = BenchmarkComparisonEngine.Compare(
            lunaWithCasePromptDrift,
            haikuR1,
            new BenchmarkComparisonOptions(TimeProvider: clock));
        Assert.False(promptDriftComparison.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Contains("prompt_hash_mismatch", promptDriftComparison.EnvelopeAndParity.ParityMismatches);

        // Single-case provider schema hash drift on case index 3 (not case 0) must fail closed.
        var driftedSchemaHash = new string('d', 64);
        var haikuWithCaseSchemaDrift = haikuR1 with
        {
            Cases = haikuR1.Cases
                .Select((c, i) => i == 3 ? c with { ProviderSchemaHash = driftedSchemaHash } : c)
                .ToArray()
        };
        var schemaDriftComparison = BenchmarkComparisonEngine.Compare(
            lunaR1,
            haikuWithCaseSchemaDrift,
            new BenchmarkComparisonOptions(TimeProvider: clock));
        Assert.False(schemaDriftComparison.EnvelopeAndParity.IsMatchedCorpusAndScorer);
        Assert.Contains("provider_schema_hash_mismatch", schemaDriftComparison.EnvelopeAndParity.ParityMismatches);
    }

    [Fact]
    public void BenchmarkV2ReportWriterHandlesDuplicateOutcomesAndSynchronizesTopLevelRunTotals()
    {
        var extractionIds = SyntheticExtractionBenchmarkV2.Cases.Select(c => c.Id).ToArray();
        // Initial telemetry has only 4 of 5 extraction cases executed (case 4 is Missing) and case 0 is Failed.
        var initialOutcomes = new[]
        {
            new BenchmarkV2CaseOutcome(extractionIds[0], "extraction", false, [BenchmarkV2ResultCode.MissingRequiredConcept], [BenchmarkV2OutcomeCategory.AdjudicationOutcome], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[1], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[2], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[3], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna")
        };
        var initialTelemetry = BenchmarkRunTelemetryFactory.CreateV2(
            initialOutcomes,
            BenchmarkWorkflowSelection.Extraction,
            providerSelection: BenchmarkProviderSelection.Default,
            sourceRevision: ValidCommitSha);
        Assert.Equal(4, initialTelemetry.ExecutedCaseCount);
        Assert.Equal(1, initialTelemetry.MissingCaseCount);
        Assert.Equal(BenchmarkUsageCompleteness.IncompleteMissingCases, initialTelemetry.Usage.CompletenessStatus);

        // Final report includes a duplicate (Workflow, CaseId) entry for case 0 (last wins -> Passed)
        // plus the previously missing case 4 (Passed, 2 attempts with 1 retry).
        var reportOutcomes = new[]
        {
            new BenchmarkV2CaseOutcome(extractionIds[0], "extraction", false, [BenchmarkV2ResultCode.MissingRequiredConcept], [BenchmarkV2OutcomeCategory.AdjudicationOutcome], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[0], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[1], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[2], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[3], "extraction", true, [], [], 1, new BenchmarkTokenUsage(100, 20), "gpt-6-luna"),
            new BenchmarkV2CaseOutcome(extractionIds[4], "extraction", true, [], [], 2, new BenchmarkTokenUsage(100, 20), "gpt-6-luna")
        };
        var report = new BenchmarkV2Report(
            reportOutcomes,
            [new BenchmarkV2WorkflowResult("extraction", 5, 5)],
            BenchmarkV2RunManifestFactory.Create(reportOutcomes),
            LunaExperimentArm.None,
            initialTelemetry);

        using var writer = new StringWriter();
        BenchmarkV2ReportWriter.Write(report, writer);
        var telemetryLine = writer.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Single(l => l.StartsWith(BenchmarkTelemetrySerializer.LinePrefix, StringComparison.Ordinal));

        Assert.True(BenchmarkTelemetrySerializer.TryDeserialize(telemetryLine, out var synced));
        Assert.NotNull(synced);
        Assert.Equal(5, synced!.PlannedCaseCount);
        Assert.Equal(5, synced.ExecutedCaseCount);
        Assert.Equal(0, synced.MissingCaseCount);
        Assert.Equal(6, synced.TotalAttempts);
        Assert.Equal(1, synced.TotalRetries);
        Assert.Equal(BenchmarkCaseExecutionStatus.Passed, synced.Cases[0].Status);
        Assert.Equal(BenchmarkCaseExecutionStatus.Passed, synced.Cases[4].Status);
        Assert.Equal(5, synced.Workflows[0].ExecutedCaseCount);
        Assert.Equal(5, synced.Workflows[0].PassedCaseCount);
        Assert.Equal(500, synced.Usage.InputTokens);
        Assert.Equal(100, synced.Usage.OutputTokens);
        Assert.Equal(BenchmarkUsageCompleteness.IncompleteMissingAttemptUsage, synced.Usage.CompletenessStatus);
    }

    [Fact]
    public void RateCardSourceReferenceAndLongContextCacheMetadataAreConsistentAcrossValidationAndSerialization()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 21, 30, 0, TimeSpan.Zero));
        var validCard = new BenchmarkRateCard(
            ProviderIdentifier: "anthropic",
            ModelIdentifier: "claude-haiku-5-5",
            EffectiveDate: new DateOnly(2026, 11, 28),
            SourceKind: BenchmarkRateSourceKind.OwnerSupplied,
            InputUsdPerMillionTokens: 1.00m,
            OutputUsdPerMillionTokens: 5.00m,
            SourceReference: "owner-supplied-2026-11-28",
            CachedInputUsdPerMillionTokens: 0.10m,
            CacheCreationInputUsdPerMillionTokens: 1.25m,
            StandardTierMaxInputTokens: 200_000,
            LongContextInputUsdPerMillionTokens: 2.00m,
            LongContextOutputUsdPerMillionTokens: 10.00m,
            LongContextCachedInputUsdPerMillionTokens: 0.20m,
            LongContextCacheCreationInputUsdPerMillionTokens: 2.50m);
        validCard.Validate();

        // Arbitrary or malformed SourceReference values rejected at rate-card validation boundary.
        Assert.Throws<ArgumentException>(() => (validCard with { SourceReference = "arbitrary-unallowlisted-ref" }).Validate());
        Assert.Throws<ArgumentException>(() => (validCard with { SourceReference = "openai-pricing-2026-99-99" }).Validate());

        var extractionIds = SyntheticExtractionBenchmarkV2.Cases.Select(c => c.Id).ToArray();
        var lunaRun = BuildExtractionTelemetry(BenchmarkProviderSelection.Default, 1, extractionIds.Select(id => (id, true)).ToArray());
        var haikuRun = BuildExtractionTelemetry(BenchmarkProviderSelection.AnthropicHaiku55, 1, extractionIds.Select(id => (id, true)).ToArray());

        var comparison = BenchmarkComparisonEngine.Compare(
            [lunaRun],
            [haikuRun],
            new BenchmarkComparisonOptions(
                RateCards: [validCard],
                TimeProvider: clock));

        Assert.NotNull(comparison.EstimatedCosts);
        Assert.Equal("owner-supplied-2026-11-28", comparison.EstimatedCosts!.Right.RateMetadata!.SourceReference);
        Assert.Equal(0.20m, comparison.EstimatedCosts.Right.RateMetadata.LongContextCachedInputUsdPerMillionTokens);
        Assert.Equal(2.50m, comparison.EstimatedCosts.Right.RateMetadata.LongContextCacheCreationInputUsdPerMillionTokens);

        using var writer = new StringWriter();
        BenchmarkComparisonReportWriter.Write(comparison, writer);
        var costLine = writer.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Single(l => l.StartsWith(BenchmarkComparisonReportWriter.EstimatedCostLinePrefix, StringComparison.Ordinal));
        var costJson = costLine[BenchmarkComparisonReportWriter.EstimatedCostLinePrefix.Length..];
        using var doc = JsonDocument.Parse(costJson);
        var rightMeta = doc.RootElement.GetProperty("right").GetProperty("rateMetadata");
        Assert.Equal("owner-supplied-2026-11-28", rightMeta.GetProperty("sourceReference").GetString());
        Assert.Equal(0.20m, rightMeta.GetProperty("longContextCachedInputUsdPerMillionTokens").GetDecimal());
        Assert.Equal(2.50m, rightMeta.GetProperty("longContextCacheCreationInputUsdPerMillionTokens").GetDecimal());
    }

    [Fact]
    public void CasesWithCompleteRepeatsAndComparisonSanitizerHardenPartialRepeatsIntervalsAndStrippedCounts()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 22, 30, 0, TimeSpan.Zero));
        var extractionIds = SyntheticExtractionBenchmarkV2.Cases.Select(c => c.Id).ToArray();

        var lunaR1 = BuildExtractionTelemetry(BenchmarkProviderSelection.Default, 1, extractionIds.Select(id => (id, true)).ToArray());
        var lunaR2 = BuildExtractionTelemetry(BenchmarkProviderSelection.Default, 2, extractionIds.Select(id => (id, true)).ToArray());
        var haikuR1 = BuildExtractionTelemetry(BenchmarkProviderSelection.AnthropicHaiku55, 1, extractionIds.Select(id => (id, false)).ToArray());
        // Repeat 2 omits extractionIds[4], so only 4 cases have all repeats complete while 5 cases have >=1 complete repeat.
        var haikuR2Partial = BuildExtractionTelemetry(
            BenchmarkProviderSelection.AnthropicHaiku55,
            2,
            extractionIds.Take(4).Select(id => (id, false)).ToArray());

        var comparison = BenchmarkComparisonEngine.Compare(
            [lunaR1, lunaR2],
            [haikuR1, haikuR2Partial],
            new BenchmarkComparisonOptions(PlannedRepeats: 2, TimeProvider: clock));

        var stats = Assert.Single(Assert.Single(comparison.Arms).Workflows).Statistics;
        Assert.Equal(5, stats.PlannedCases);
        Assert.Equal(2, stats.PlannedRepeats);
        Assert.Equal(4, stats.CasesWithCompleteRepeats);
        Assert.Equal(1.0, stats.CaseWeightedMeanDifference);

        // Poison PerRepeatIntervals, CaseClusterBootstrap95, and StrippedConstraints before Sanitize.
        var poisoned = comparison with
        {
            EnvelopeAndParity = comparison.EnvelopeAndParity with
            {
                WorkflowSchemaDifferences =
                [
                    comparison.EnvelopeAndParity.WorkflowSchemaDifferences[0] with
                    {
                        RightStrippedConstraintCount = 999,
                        RightStrippedConstraints =
                        [
                            .. comparison.EnvelopeAndParity.WorkflowSchemaDifferences[0].RightStrippedConstraints,
                            new AnthropicStrippedConstraint("unsafe-path!", "maxItems", "bad")
                        ]
                    }
                ]
            },
            Arms =
            [
                comparison.Arms[0] with
                {
                    Workflows =
                    [
                        comparison.Arms[0].Workflows[0] with
                        {
                            Statistics = stats with
                            {
                                PerRepeatIntervals =
                                [
                                    stats.PerRepeatIntervals[0] with
                                    {
                                        PointDifference = double.NaN,
                                        ConservativeLower95 = double.NegativeInfinity,
                                        ConservativeUpper95 = 2.5,
                                        WorstCaseMissingConservativeLower95 = double.PositiveInfinity
                                    }
                                ],
                                CaseClusterBootstrap95 = stats.CaseClusterBootstrap95! with
                                {
                                    Lower95 = double.NaN,
                                    Upper95 = double.PositiveInfinity
                                }
                            }
                        }
                    ]
                }
            ]
        };

        var sanitized = BenchmarkComparisonReportWriter.Sanitize(poisoned);
        var safeStats = sanitized.Arms[0].Workflows[0].Statistics;
        Assert.Null(safeStats.PerRepeatIntervals[0].PointDifference);
        Assert.Null(safeStats.PerRepeatIntervals[0].ConservativeLower95);
        Assert.Null(safeStats.PerRepeatIntervals[0].ConservativeUpper95);
        Assert.Equal(-1.0, safeStats.PerRepeatIntervals[0].WorstCaseMissingConservativeLower95);
        Assert.Equal(-1.0, safeStats.CaseClusterBootstrap95!.Lower95);
        Assert.Equal(1.0, safeStats.CaseClusterBootstrap95.Upper95);

        var safeSchemaDiff = Assert.Single(sanitized.EnvelopeAndParity.WorkflowSchemaDifferences);
        Assert.Equal(safeSchemaDiff.RightStrippedConstraints.Count, safeSchemaDiff.RightStrippedConstraintCount);
        Assert.Equal(18, safeSchemaDiff.RightStrippedConstraintCount);
    }

    [Fact]
    public async Task CliSupportsRepeatIndexAndOfflineCompareModeWithFailClosedValidation()
    {
        var outWriter = new StringWriter();
        var errWriter = new StringWriter();
        Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "preflight",
                "--provider", "anthropic",
                "--model", "claude-haiku-5-5",
                "--benchmark-version", "v2",
                "--workflow", "all",
                "--repeat-index", "3",
                "--source-revision", ValidCommitSha
            ],
            outWriter,
            errWriter,
            _ => null));
        Assert.Contains("repeat_index=3", outWriter.ToString());

        foreach (var badRepeat in new[] { "0", "-1", "1001", "abc" })
        {
            var badErr = new StringWriter();
            Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
                ["--mode", "preflight", "--benchmark-version", "v2", "--repeat-index", badRepeat],
                new StringWriter(),
                badErr,
                _ => null));
            Assert.Contains("--repeat-index", badErr.ToString());
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"provider-benchmark-compare-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
            var haikuR1 = await ExecuteFakeV2ArmAsync(
                BenchmarkProviderSelection.AnthropicHaiku55,
                LunaExperimentArm.None,
                clock,
                "claude-haiku-5-5",
                120,
                ValidCommitSha,
                repeatIndex: 1);
            var lunaR1 = await ExecuteFakeV2ArmAsync(
                BenchmarkProviderSelection.Default,
                LunaExperimentArm.None,
                clock,
                "gpt-6-luna-2026-11-28",
                150,
                ValidCommitSha,
                repeatIndex: 1);
            var haikuR2 = await ExecuteFakeV2ArmAsync(
                BenchmarkProviderSelection.AnthropicHaiku55,
                LunaExperimentArm.None,
                clock,
                "claude-haiku-5-5",
                110,
                ValidCommitSha,
                repeatIndex: 2);
            var lunaR2 = await ExecuteFakeV2ArmAsync(
                BenchmarkProviderSelection.Default,
                LunaExperimentArm.None,
                clock,
                "gpt-6-luna-2026-11-28",
                140,
                ValidCommitSha,
                repeatIndex: 2);

            // Include UTF-8 BOM on one file and unrelated execution_order.log noise to mirror Windows PowerShell output.
            WriteReportToFile(Path.Combine(tempDir, "r1_anthropic_baseline.log"), haikuR1, withBom: true);
            WriteReportToFile(Path.Combine(tempDir, "r1_openai_baseline.log"), lunaR1, withBom: false);
            WriteReportToFile(Path.Combine(tempDir, "r2_anthropic_baseline.log"), haikuR2, withBom: false);
            WriteReportToFile(Path.Combine(tempDir, "r2_openai_baseline.log"), lunaR2, withBom: false);
            await File.WriteAllTextAsync(
                Path.Combine(tempDir, "execution_order.log"),
                "=== START 2026-11-28T12:00:00Z rep=1 provider=anthropic arm=baseline ===\n");

            var compareOut = new StringWriter();
            var compareErr = new StringWriter();
            var exitCode = await ProviderBenchmarkCommand.RunAsync(
                [
                    "--mode", "compare",
                    "--input-dir", tempDir,
                    "--planned-repeats", "2",
                    "--extraction-margin", "0.20",
                    "--retrieval-margin", "0.17",
                    "--evaluation-margin", "0.17",
                    "--include-estimated-cost", "true"
                ],
                compareOut,
                compareErr,
                _ => null);

            Assert.Equal(0, exitCode);
            Assert.Equal(string.Empty, compareErr.ToString());

            var lines = compareOut.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var comparisonLine = Assert.Single(lines, l => l.StartsWith(BenchmarkComparisonReportWriter.ComparisonLinePrefix, StringComparison.Ordinal));
            var costLine = Assert.Single(lines, l => l.StartsWith(BenchmarkComparisonReportWriter.EstimatedCostLinePrefix, StringComparison.Ordinal));
            Assert.Equal(3, lines.Count(l => l.StartsWith("comparison_workflow_v1 ", StringComparison.Ordinal)));

            using var compDoc = JsonDocument.Parse(comparisonLine[BenchmarkComparisonReportWriter.ComparisonLinePrefix.Length..]);
            Assert.Equal("anthropic", compDoc.RootElement.GetProperty("leftProvider").GetProperty("providerIdentifier").GetString());
            Assert.Equal("openai", compDoc.RootElement.GetProperty("rightProvider").GetProperty("providerIdentifier").GetString());
            Assert.Equal(2, compDoc.RootElement.GetProperty("leftProvider").GetProperty("runCount").GetInt32());
            Assert.Equal(2, compDoc.RootElement.GetProperty("rightProvider").GetProperty("runCount").GetInt32());
            Assert.Equal(
                "provider_plus_envelope_workflow_comparison",
                compDoc.RootElement.GetProperty("envelopeAndParity").GetProperty("comparisonClassification").GetString());

            using var costDoc = JsonDocument.Parse(costLine[BenchmarkComparisonReportWriter.EstimatedCostLinePrefix.Length..]);
            Assert.True(costDoc.RootElement.GetProperty("isEstimated").GetBoolean());
            Assert.False(costDoc.RootElement.GetProperty("isBilledCost").GetBoolean());

            // Duplicate cell detection fails closed.
            WriteReportToFile(Path.Combine(tempDir, "r1_anthropic_baseline_duplicate.log"), haikuR1, withBom: false);
            var dupErr = new StringWriter();
            Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
                ["--mode", "compare", "--input-dir", tempDir],
                new StringWriter(),
                dupErr,
                _ => null));
            Assert.Contains("Duplicate telemetry run", dupErr.ToString());

            File.Delete(Path.Combine(tempDir, "r1_anthropic_baseline_duplicate.log"));

            // Malformed or invalid-schema telemetry lines fail closed (never silently coerced to openai).
            var invalidPayloads = new[]
            {
                "{not-valid-json",
                "{}",
                "{\"telemetryVersion\":\"2.1\",\"benchmarkVersion\":\"2\",\"arm\":\"baseline\",\"repeatIndex\":2,\"providerEnvelope\":{\"providerIdentifier\":\"gemini\",\"requestedModel\":\"gemini-3\"},\"workflows\":[],\"cases\":[]}",
                "{\"telemetryVersion\":\"2.1\",\"benchmarkVersion\":\"2\",\"arm\":\"unknown-arm\",\"repeatIndex\":1,\"providerEnvelope\":{\"providerIdentifier\":\"openai\",\"requestedModel\":\"gpt-6-luna\"},\"workflows\":[],\"cases\":[]}",
                "{\"telemetryVersion\":\"2.1\",\"benchmarkVersion\":\"2\",\"arm\":\"baseline\",\"repeatIndex\":0,\"providerEnvelope\":{\"providerIdentifier\":\"openai\",\"requestedModel\":\"gpt-6-luna\"},\"workflows\":[],\"cases\":[]}",
                "{\"telemetryVersion\":\"2.1\",\"benchmarkVersion\":\"2\",\"arm\":\"baseline\",\"repeatIndex\":-5,\"providerEnvelope\":{\"providerIdentifier\":\"openai\",\"requestedModel\":\"gpt-6-luna\"},\"workflows\":[],\"cases\":[]}",
                "{\"telemetryVersion\":\"2.1\",\"benchmarkVersion\":\"2\",\"arm\":\"baseline\",\"repeatIndex\":1001,\"providerEnvelope\":{\"providerIdentifier\":\"openai\",\"requestedModel\":\"gpt-6-luna\"},\"workflows\":[],\"cases\":[]}",
                "{\"telemetryVersion\":\"9.9\",\"benchmarkVersion\":\"2\",\"arm\":\"baseline\",\"repeatIndex\":1,\"providerEnvelope\":{\"providerIdentifier\":\"openai\",\"requestedModel\":\"gpt-6-luna\"},\"workflows\":[],\"cases\":[]}",
                "{\"telemetryVersion\":\"2.1\",\"benchmarkVersion\":\"2\",\"arm\":\"baseline\",\"repeatIndex\":1,\"providerEnvelope\":{\"providerIdentifier\":\"openai\",\"requestedModel\":\"gpt-6-luna\"}}"
            };
            var corruptPath = Path.Combine(tempDir, "corrupt.log");
            foreach (var invalidPayload in invalidPayloads)
            {
                await File.WriteAllTextAsync(
                    corruptPath,
                    BenchmarkTelemetrySerializer.LinePrefix + invalidPayload + "\n");
                var corruptErr = new StringWriter();
                Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(
                    ["--mode", "compare", "--input-dir", tempDir],
                    new StringWriter(),
                    corruptErr,
                    _ => null));
                Assert.Contains("Malformed or unsupported telemetry_v2_1=", corruptErr.ToString());
            }

            File.Delete(corruptPath);

            // Swapped direction (--left-provider openai --right-provider anthropic) works as expected.
            var swappedOut = new StringWriter();
            var swappedErr = new StringWriter();
            Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
                [
                    "--mode", "compare",
                    "--input-dir", tempDir,
                    "--left-provider", "openai",
                    "--right-provider", "anthropic",
                    "--planned-repeats", "2"
                ],
                swappedOut,
                swappedErr,
                _ => null));
            Assert.Equal(string.Empty, swappedErr.ToString());
            var swappedLine = swappedOut.ToString()
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Single(l => l.StartsWith(BenchmarkComparisonReportWriter.ComparisonLinePrefix, StringComparison.Ordinal));
            using (var swappedDoc = JsonDocument.Parse(swappedLine[BenchmarkComparisonReportWriter.ComparisonLinePrefix.Length..]))
            {
                Assert.Equal("openai", swappedDoc.RootElement.GetProperty("leftProvider").GetProperty("providerIdentifier").GetString());
                Assert.Equal("anthropic", swappedDoc.RootElement.GetProperty("rightProvider").GetProperty("providerIdentifier").GetString());
            }

            // Invalid compare argument combinations fail closed.
            string[][] invalidCompareArgs =
            [
                ["--mode", "compare"],
                ["--mode", "compare", "--input-dir", Path.Combine(tempDir, "missing-dir")],
                ["--mode", "compare", "--input-dir", tempDir, "--left-provider", "openai", "--right-provider", "openai"],
                ["--mode", "compare", "--input-dir", tempDir, "--provider", "openai"],
                ["--mode", "compare", "--input-dir", tempDir, "--extraction-margin", "0"],
                ["--mode", "compare", "--input-dir", tempDir, "--retrieval-margin", "1.5"],
                ["--mode", "compare", "--input-dir", tempDir, "--include-estimated-cost", "maybe"],
                ["--mode", "preflight", "--input-dir", tempDir]
            ];
            foreach (var badArgs in invalidCompareArgs)
            {
                Assert.Equal(2, await ProviderBenchmarkCommand.RunAsync(badArgs, new StringWriter(), new StringWriter(), _ => null));
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task CliCompareHandlesOneSidedDirectoriesBomWhitespaceAndLiveRepeatIndexPropagation()
    {
        var clock = new FakeBenchmarkClock(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var openaiRun = await ExecuteFakeV2ArmAsync(
            BenchmarkProviderSelection.Default,
            LunaExperimentArm.None,
            clock,
            "gpt-6-luna-2026-11-28",
            100,
            ValidCommitSha,
            repeatIndex: 1);
        var anthropicRun = await ExecuteFakeV2ArmAsync(
            BenchmarkProviderSelection.AnthropicHaiku55,
            LunaExperimentArm.None,
            clock,
            "claude-haiku-5-5",
            90,
            ValidCommitSha,
            repeatIndex: 1);

        // 1. OpenAI-only directory under default (left=anthropic, right=openai) preserves Anthropic identity & Option A parity.
        var openAiOnlyDir = Path.Combine(Path.GetTempPath(), $"provider-benchmark-openai-only-{Guid.NewGuid():N}");
        var anthropicOnlyDir = Path.Combine(Path.GetTempPath(), $"provider-benchmark-anthropic-only-{Guid.NewGuid():N}");
        Directory.CreateDirectory(openAiOnlyDir);
        Directory.CreateDirectory(anthropicOnlyDir);
        try
        {
            // Also verify BOM followed by leading spaces is parsed cleanly.
            var telemetryLine = BenchmarkTelemetrySerializer.LinePrefix + BenchmarkTelemetrySerializer.Serialize(openaiRun.Telemetry!);
            await File.WriteAllTextAsync(
                Path.Combine(openAiOnlyDir, "r1_openai_baseline.log"),
                "\uFEFF   " + telemetryLine + "\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var oaiOut = new StringWriter();
            var oaiErr = new StringWriter();
            Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
                ["--mode", "compare", "--input-dir", openAiOnlyDir, "--include-estimated-cost", "true"],
                oaiOut,
                oaiErr,
                _ => null));
            Assert.Equal(string.Empty, oaiErr.ToString());

            var oaiLines = oaiOut.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var oaiComp = Assert.Single(oaiLines, l => l.StartsWith(BenchmarkComparisonReportWriter.ComparisonLinePrefix, StringComparison.Ordinal));
            var oaiCost = Assert.Single(oaiLines, l => l.StartsWith(BenchmarkComparisonReportWriter.EstimatedCostLinePrefix, StringComparison.Ordinal));

            using (var doc = JsonDocument.Parse(oaiComp[BenchmarkComparisonReportWriter.ComparisonLinePrefix.Length..]))
            {
                Assert.Equal("anthropic", doc.RootElement.GetProperty("leftProvider").GetProperty("providerIdentifier").GetString());
                Assert.Equal("claude-haiku-5-5", doc.RootElement.GetProperty("leftProvider").GetProperty("requestedModel").GetString());
                Assert.Equal(0, doc.RootElement.GetProperty("leftProvider").GetProperty("runCount").GetInt32());
                Assert.Equal("openai", doc.RootElement.GetProperty("rightProvider").GetProperty("providerIdentifier").GetString());
                Assert.Equal(1, doc.RootElement.GetProperty("rightProvider").GetProperty("runCount").GetInt32());
                Assert.True(doc.RootElement.GetProperty("envelopeAndParity").GetProperty("settingDifferences").GetArrayLength() > 0);
                foreach (var wfDiff in doc.RootElement.GetProperty("envelopeAndParity").GetProperty("workflowSchemaDifferences").EnumerateArray())
                {
                    if (wfDiff.GetProperty("workflow").GetString() == "retrieval")
                    {
                        Assert.True(wfDiff.GetProperty("providerSchemasIdentical").GetBoolean());
                    }
                    else
                    {
                        Assert.False(wfDiff.GetProperty("providerSchemasIdentical").GetBoolean());
                    }
                }
            }

            using (var costDoc = JsonDocument.Parse(oaiCost[BenchmarkComparisonReportWriter.EstimatedCostLinePrefix.Length..]))
            {
                Assert.Equal("anthropic", costDoc.RootElement.GetProperty("left").GetProperty("providerIdentifier").GetString());
                Assert.Equal("openai", costDoc.RootElement.GetProperty("right").GetProperty("providerIdentifier").GetString());
            }

            // 2. Anthropic-only directory under default (left=anthropic, right=openai) preserves OpenAI identity on the right side.
            WriteReportToFile(Path.Combine(anthropicOnlyDir, "r1_anthropic_baseline.log"), anthropicRun, withBom: false);
            var antOut = new StringWriter();
            var antErr = new StringWriter();
            Assert.Equal(0, await ProviderBenchmarkCommand.RunAsync(
                ["--mode", "compare", "--input-dir", anthropicOnlyDir, "--include-estimated-cost", "true"],
                antOut,
                antErr,
                _ => null));
            Assert.Equal(string.Empty, antErr.ToString());

            var antLines = antOut.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var antComp = Assert.Single(antLines, l => l.StartsWith(BenchmarkComparisonReportWriter.ComparisonLinePrefix, StringComparison.Ordinal));
            var antCost = Assert.Single(antLines, l => l.StartsWith(BenchmarkComparisonReportWriter.EstimatedCostLinePrefix, StringComparison.Ordinal));

            using (var doc = JsonDocument.Parse(antComp[BenchmarkComparisonReportWriter.ComparisonLinePrefix.Length..]))
            {
                Assert.Equal("anthropic", doc.RootElement.GetProperty("leftProvider").GetProperty("providerIdentifier").GetString());
                Assert.Equal(1, doc.RootElement.GetProperty("leftProvider").GetProperty("runCount").GetInt32());
                Assert.Equal("openai", doc.RootElement.GetProperty("rightProvider").GetProperty("providerIdentifier").GetString());
                Assert.Equal("gpt-6-luna", doc.RootElement.GetProperty("rightProvider").GetProperty("requestedModel").GetString());
                Assert.Equal(0, doc.RootElement.GetProperty("rightProvider").GetProperty("runCount").GetInt32());
            }

            using (var costDoc = JsonDocument.Parse(antCost[BenchmarkComparisonReportWriter.EstimatedCostLinePrefix.Length..]))
            {
                Assert.Equal("anthropic", costDoc.RootElement.GetProperty("left").GetProperty("providerIdentifier").GetString());
                Assert.Equal("openai", costDoc.RootElement.GetProperty("right").GetProperty("providerIdentifier").GetString());
            }
        }
        finally
        {
            if (Directory.Exists(openAiOnlyDir))
            {
                Directory.Delete(openAiOnlyDir, recursive: true);
            }

            if (Directory.Exists(anthropicOnlyDir))
            {
                Directory.Delete(anthropicOnlyDir, recursive: true);
            }
        }

        // 3. Live-synthetic mode propagates --repeat-index 3 into emitted telemetry_v2_1= using fake HTTP handlers.
        var extIdx = 0;
        var liveOut = new StringWriter();
        var liveErr = new StringWriter();
        var liveExit = await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "live-synthetic",
                "--provider", "anthropic",
                "--model", "claude-haiku-5-5",
                "--benchmark-version", "v2",
                "--workflow", "extraction",
                "--repeat-index", "3",
                "--source-revision", ValidCommitSha,
                "--independent-authorization", "true",
                "--disclosure-verified", "true",
                "--data-transmission-approved", "true",
                "--provider-controls-verified", "true",
                "--confirm-synthetic-only", "true"
            ],
            liveOut,
            liveErr,
            name => name == "ANTHROPIC_API_KEY" ? "fake-test-key" : null,
            _ => new ScriptedHandler((_, _) =>
            {
                var json = JsonSerializer.Serialize(SyntheticExtractionBenchmarkV2.Cases[extIdx++].Output, JsonOptions);
                return Task.FromResult(WrapProviderSuccess(isAnthropic: true, "claude-haiku-5-5", json));
            }));

        Assert.Equal(0, liveExit);
        Assert.Equal(string.Empty, liveErr.ToString());
        var emittedTelemetryLine = liveOut.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Single(l => l.StartsWith(BenchmarkTelemetrySerializer.LinePrefix, StringComparison.Ordinal));
        Assert.True(BenchmarkTelemetrySerializer.TryDeserializeStrict(emittedTelemetryLine, out var parsedLive));
        Assert.Equal(3, parsedLive!.RepeatIndex);
        Assert.All(parsedLive.Cases, c => Assert.Equal(3, c.RepeatIndex));
    }

    private static void WriteReportToFile(string path, BenchmarkV2Report report, bool withBom)
    {
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: withBom));
        BenchmarkV2ReportWriter.Write(report, writer);
    }

    private static async Task<BenchmarkV2Report> ExecuteFakeV2ArmAsync(
        BenchmarkProviderSelection provider,
        LunaExperimentArm arm,
        FakeBenchmarkClock clock,
        string returnedModel,
        double attemptLatencyMs,
        string sourceRevision,
        int repeatIndex = 1)
    {
        var collector = new BenchmarkTelemetryCollector(
            clock,
            provider,
            arm,
            sourceRevision,
            repeatIndex);
        var isAnthropic = provider.ProviderIdentifier == BenchmarkProviders.Anthropic;

        var extIdx = 0;
        using var extClient = collector.CreateHttpClient("extraction", new ScriptedHandler((_, _) =>
        {
            clock.AdvanceMilliseconds(attemptLatencyMs);
            var json = JsonSerializer.Serialize(SyntheticExtractionBenchmarkV2.Cases[extIdx++].Output, JsonOptions);
            return Task.FromResult(WrapProviderSuccess(isAnthropic, returnedModel, json));
        }));

        var retIdx = 0;
        using var retClient = collector.CreateHttpClient("retrieval", new ScriptedHandler(async (req, ct) =>
        {
            clock.AdvanceMilliseconds(attemptLatencyMs);
            var body = await req.Content!.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var projStr = isAnthropic
                ? doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!
                : doc.RootElement.GetProperty("input")[1].GetProperty("content").GetString()!;
            using var proj = JsonDocument.Parse(projStr);
            var conceptAliases = proj.RootElement.GetProperty("concepts").EnumerateArray()
                .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("alias").GetString()!, StringComparer.Ordinal);
            var relAliases = proj.RootElement.GetProperty("relationships").EnumerateArray()
                .ToDictionary(
                    r => (r.GetProperty("fromConceptAlias").GetString()!, r.GetProperty("toConceptAlias").GetString()!, r.GetProperty("type").GetString()!),
                    r => r.GetProperty("alias").GetString()!);
            var sel = RetrievalGenerationBenchmarkV2.Cases[retIdx++].AcceptedSelections[0];
            var item = new
            {
                exerciseType = sel.ExerciseType,
                conceptAliases = sel.ConceptNames.Select(n => conceptAliases[n]).ToArray(),
                relationshipAlias = sel.RelationshipFromName is null
                    ? null
                    : relAliases[(conceptAliases[sel.RelationshipFromName], conceptAliases[sel.RelationshipToName!], sel.RelationshipType!.Value.ToString())]
            };
            var json = JsonSerializer.Serialize(new { version = RetrievalItemGenerationVersions.Current, items = new[] { item } });
            return WrapProviderSuccess(isAnthropic, returnedModel, json);
        }));

        var evalIdx = 0;
        using var evalClient = collector.CreateHttpClient("evaluation", new ScriptedHandler((_, _) =>
        {
            clock.AdvanceMilliseconds(attemptLatencyMs);
            var testCase = AnswerEvaluationBenchmarkV2.Cases[evalIdx++];
            var expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id);
            var evidence = testCase.Input.ReferenceAnswer;
            var res = new AnswerEvaluationResult(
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
            var json = JsonSerializer.Serialize(res, JsonOptions);
            return Task.FromResult(WrapProviderSuccess(isAnthropic, returnedModel, json));
        }));

        IKnowledgeProcessor kp = isAnthropic
            ? new AnthropicKnowledgeProcessor(extClient, AnthropicTestKey, AnthropicOptions())
            : new OpenAiKnowledgeProcessor(extClient, OpenAiTestKey, new OpenAiKnowledgeProcessorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20));
        IRetrievalItemGenerator rg = isAnthropic
            ? new AnthropicRetrievalItemGenerator(retClient, AnthropicTestKey, AnthropicOptions())
            : new OpenAiRetrievalItemGenerator(retClient, OpenAiTestKey, new OpenAiRetrievalItemGeneratorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 30, 2, 20));
        IAnswerEvaluator ae = isAnthropic
            ? new AnthropicAnswerEvaluator(evalClient, AnthropicTestKey, AnthropicOptions())
            : new OpenAiAnswerEvaluator(evalClient, OpenAiTestKey, new OpenAiAnswerEvaluatorOptions(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20));

        var runner = new BenchmarkRunner(kp, rg, ae, arm, provider, collector, clock, sourceRevision);
        return await runner.RunV2Async(BenchmarkWorkflowSelection.All, CancellationToken.None);
    }

    private static BenchmarkRunTelemetry BuildExtractionTelemetry(
        BenchmarkProviderSelection provider,
        int repeatIndex,
        IReadOnlyList<(string CaseId, bool Passed)> statuses)
    {
        var outcomes = statuses
            .Select(s => new BenchmarkV2CaseOutcome(
                s.CaseId,
                "extraction",
                s.Passed,
                s.Passed ? [] : [BenchmarkV2ResultCode.MissingRequiredConcept],
                s.Passed ? [] : [BenchmarkV2OutcomeCategory.AdjudicationOutcome],
                AttemptCount: 1,
                ProviderUsage: new BenchmarkTokenUsage(120, 40),
                ModelSnapshot: provider.ModelIdentifier))
            .ToArray();

        return BenchmarkRunTelemetryFactory.CreateV2(
            outcomes,
            BenchmarkWorkflowSelection.Extraction,
            providerSelection: provider,
            lunaExperiment: LunaExperimentArm.None,
            sourceRevision: ValidCommitSha,
            repeatIndex: repeatIndex);
    }

    private static AnthropicBenchmarkProviderOptions AnthropicOptions() =>
        new(true, true, 131_072, 2_048, 262_144, 262_144, 60, 2, 20);

    private static HttpResponseMessage WrapProviderSuccess(bool isAnthropic, string returnedModel, string jsonText)
    {
        if (isAnthropic)
        {
            return JsonHttpResponse(HttpStatusCode.OK, new
            {
                id = SensitiveRequestId,
                type = "message",
                role = "assistant",
                model = returnedModel,
                stop_reason = "end_turn",
                content = new object[]
                {
                    new { type = "thinking", thinking = "", signature = "sig_1" },
                    new { type = "text", text = jsonText }
                },
                usage = new
                {
                    input_tokens = 140,
                    cache_creation_input_tokens = 10,
                    cache_read_input_tokens = 20,
                    output_tokens = 35
                }
            });
        }

        return JsonHttpResponse(HttpStatusCode.OK, new
        {
            id = SensitiveRequestId,
            model = returnedModel,
            status = "completed",
            usage = new
            {
                input_tokens = 170,
                input_tokens_details = new { cached_tokens = 30 },
                output_tokens = 45,
                output_tokens_details = new { reasoning_tokens = 15 }
            },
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
    }

    private static HttpResponseMessage JsonHttpResponse(HttpStatusCode statusCode, object payload) =>
        new(statusCode)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private sealed class ScriptedHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }

    private sealed class FakeBenchmarkClock(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _utcNow.UtcTicks;

        public void AdvanceMilliseconds(double milliseconds) =>
            _utcNow = _utcNow.AddTicks((long)Math.Round(milliseconds * TimeSpan.TicksPerMillisecond));
    }
}
