using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.ReviewSessions;
using PersonalLearning.Infrastructure.RetrievalItems;

namespace ProviderBenchmark;

public sealed class BenchmarkRunner(
    IKnowledgeProcessor knowledgeProcessor,
    IRetrievalItemGenerator retrievalItemGenerator,
    IAnswerEvaluator answerEvaluator,
    LunaExperimentArm lunaExperiment = LunaExperimentArm.None,
    BenchmarkProviderSelection? providerSelection = null,
    BenchmarkTelemetryCollector? telemetryCollector = null,
    TimeProvider? timeProvider = null,
    string? sourceRevision = null)
{
    public async Task<BenchmarkReport> RunAsync(CancellationToken cancellationToken)
    {
        var effectiveProvider = providerSelection ??
            telemetryCollector?.ProviderSelection ??
            BenchmarkProviderSelection.Default;
        var collector = telemetryCollector ?? new BenchmarkTelemetryCollector(
            timeProvider,
            effectiveProvider,
            LunaExperimentArm.None,
            sourceRevision);

        collector.BeginRun();
        var caseOrder = 0;
        var outcomes = new List<BenchmarkCaseOutcome>(BenchmarkScoring.LogicalCallCount);

        foreach (var testCase in SyntheticBenchmarkCases.Extraction)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = collector.BeginCase("extraction", testCase.Id, ++caseOrder, cancellationToken);
            BenchmarkCaseOutcome outcome;
            string? providerCode = null;
            IReadOnlyList<BenchmarkValidationSubcode>? validationSubcodes = null;
            try
            {
                var output = await knowledgeProcessor.ExtractAsync(testCase.Request, cancellationToken);
                outcome = AttachProviderMetadata(
                    BenchmarkScoring.ScoreExtraction(testCase, output),
                    knowledgeProcessor);
                if (outcome.Failures.Contains(BenchmarkFailure.ApplicationValidationFailure) ||
                    outcome.Failures.Contains(BenchmarkFailure.FabricatedSourceReference))
                {
                    validationSubcodes = BenchmarkValidationDiagnostics.ClassifyExtraction(
                        output,
                        testCase.Request.OriginalContent);
                }
            }
            catch (KnowledgeExtractionValidationException)
            {
                validationSubcodes = [BenchmarkValidationSubcode.ContractBoundsOrEnum];
                outcome = Failed(
                    testCase.Id,
                    "extraction",
                    BenchmarkFailure.ApplicationValidationFailure,
                    BenchmarkDiagnosticFactory.ForOutcome(new BenchmarkCaseOutcome(
                        testCase.Id, "extraction", false, [BenchmarkFailure.ApplicationValidationFailure])),
                    knowledgeProcessor);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (KnowledgeProviderException exception)
            {
                providerCode = exception.Code;
                outcome = Failed(
                    testCase.Id,
                    "extraction",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(exception.Code)],
                    knowledgeProcessor);
            }
            catch
            {
                providerCode = "provider_failure";
                outcome = Failed(
                    testCase.Id,
                    "extraction",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(null)],
                    knowledgeProcessor);
            }

            var diagnostics = outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome);
            collector.CompleteCase(
                scope,
                outcome.Passed,
                BenchmarkRunTelemetryFactory.ClassifyV1CaseFailures(outcome.Passed, outcome.Failures, diagnostics),
                [],
                diagnostics,
                providerCode,
                knowledgeProcessor,
                validationSubcodes);
            outcomes.Add(outcome);
        }

        foreach (var testCase in SyntheticBenchmarkCases.Retrieval)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = collector.BeginCase("retrieval", testCase.Id, ++caseOrder, cancellationToken);
            BenchmarkCaseOutcome outcome;
            string? providerCode = null;
            IReadOnlyList<BenchmarkValidationSubcode>? validationSubcodes = null;
            try
            {
                var output = await retrievalItemGenerator.GenerateAsync(testCase.Request, cancellationToken);
                outcome = AttachProviderMetadata(
                    BenchmarkScoring.ScoreRetrieval(testCase, output),
                    retrievalItemGenerator);
                if (outcome.Failures.Contains(BenchmarkFailure.ApplicationValidationFailure))
                {
                    validationSubcodes = BenchmarkValidationDiagnostics.ClassifyRetrieval(
                        output,
                        testCase.Request.OriginalContent,
                        testCase.Request.Concepts,
                        testCase.Request.Connections);
                }
            }
            catch (RetrievalItemGenerationValidationException)
            {
                validationSubcodes = [BenchmarkValidationSubcode.ContractBoundsOrEnum];
                outcome = Failed(
                    testCase.Id,
                    "retrieval",
                    BenchmarkFailure.ApplicationValidationFailure,
                    [BenchmarkDiagnosticFactory.ForOutcome(new BenchmarkCaseOutcome(
                        testCase.Id, "retrieval", false, [BenchmarkFailure.ApplicationValidationFailure]))[0]],
                    retrievalItemGenerator);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (RetrievalItemProviderException exception)
            {
                providerCode = exception.Code;
                outcome = Failed(
                    testCase.Id,
                    "retrieval",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(exception.Code)],
                    retrievalItemGenerator);
            }
            catch
            {
                providerCode = "provider_failure";
                outcome = Failed(
                    testCase.Id,
                    "retrieval",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(null)],
                    retrievalItemGenerator);
            }

            var diagnostics = outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome);
            collector.CompleteCase(
                scope,
                outcome.Passed,
                BenchmarkRunTelemetryFactory.ClassifyV1CaseFailures(outcome.Passed, outcome.Failures, diagnostics),
                [],
                diagnostics,
                providerCode,
                retrievalItemGenerator,
                validationSubcodes);
            outcomes.Add(outcome);
        }

        foreach (var testCase in SyntheticBenchmarkCases.Evaluation)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = collector.BeginCase("evaluation", testCase.Id, ++caseOrder, cancellationToken);
            BenchmarkCaseOutcome outcome;
            string? providerCode = null;
            IReadOnlyList<BenchmarkValidationSubcode>? validationSubcodes = null;
            try
            {
                var output = await answerEvaluator.EvaluateAsync(
                    testCase.Input,
                    allowFollowUp: false,
                    cancellationToken);
                outcome = AttachProviderMetadata(
                    BenchmarkScoring.ScoreEvaluation(testCase, output),
                    answerEvaluator);
                if (outcome.Failures.Contains(BenchmarkFailure.ApplicationValidationFailure) ||
                    outcome.Failures.Contains(BenchmarkFailure.UnsupportedEvidenceAsFact))
                {
                    validationSubcodes = BenchmarkValidationDiagnostics.ClassifyEvaluation(
                        output,
                        testCase.Input,
                        allowFollowUp: false);
                }
            }
            catch (InvalidAnswerEvaluationException exception)
            {
                validationSubcodes =
                [
                    exception.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                        ? BenchmarkValidationSubcode.UnsupportedFactualClaim
                        : BenchmarkValidationSubcode.ContractBoundsOrEnum
                ];
                outcome = Failed(
                    testCase.Id,
                    "evaluation",
                    BenchmarkFailure.ApplicationValidationFailure,
                    [BenchmarkDiagnosticFactory.ForAnswerValidation(exception)],
                    answerEvaluator);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (AnswerEvaluationProviderException exception)
            {
                providerCode = exception.Code;
                outcome = Failed(
                    testCase.Id,
                    "evaluation",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(exception.Code)],
                    answerEvaluator);
            }
            catch
            {
                providerCode = "provider_failure";
                outcome = Failed(
                    testCase.Id,
                    "evaluation",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(null)],
                    answerEvaluator);
            }

            var diagnostics = outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome);
            collector.CompleteCase(
                scope,
                outcome.Passed,
                BenchmarkRunTelemetryFactory.ClassifyV1CaseFailures(outcome.Passed, outcome.Failures, diagnostics),
                [],
                diagnostics,
                providerCode,
                answerEvaluator,
                validationSubcodes);
            outcomes.Add(outcome);
        }

        collector.CompleteRun();
        var baseReport = BenchmarkScoring.EvaluateReleaseGate(outcomes) with
        {
            Provider = effectiveProvider
        };
        var telemetry = BenchmarkRunTelemetryFactory.CreateV1(baseReport, collector, sourceRevision);
        return baseReport with { Telemetry = telemetry };
    }

    public async Task<BenchmarkV2Report> RunV2Async(
        BenchmarkWorkflowSelection selection = BenchmarkWorkflowSelection.All,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(selection))
        {
            throw new ArgumentOutOfRangeException(nameof(selection));
        }

        var effectiveProvider = providerSelection ??
            telemetryCollector?.ProviderSelection ??
            BenchmarkProviderSelection.Default;
        var collector = telemetryCollector ?? new BenchmarkTelemetryCollector(
            timeProvider,
            effectiveProvider,
            lunaExperiment,
            sourceRevision);

        collector.BeginRun();
        var caseOrder = 0;
        var outcomes = new List<BenchmarkV2CaseOutcome>();

        if (selection is BenchmarkWorkflowSelection.All or BenchmarkWorkflowSelection.Extraction)
        {
            for (var index = 0; index < SyntheticExtractionBenchmarkV2.Cases.Count; index++)
            {
                var testCase = SyntheticExtractionBenchmarkV2.Cases[index];
                cancellationToken.ThrowIfCancellationRequested();
                outcomes.Add(await ExecuteV2CaseAsync(
                    testCase.Id,
                    "extraction",
                    ++caseOrder,
                    collector,
                    token => knowledgeProcessor.ExtractAsync(
                        new KnowledgeExtractionRequest(
                            Guid.Parse($"00000000-0000-0000-0000-{3000 + index:D12}"),
                            testCase.Source,
                            null,
                            null),
                        token),
                    output => SyntheticExtractionBenchmarkV2.Score(testCase, output).ResultCodes
                            .Select(BenchmarkV2Scoring.MapExtractionResult)
                        .ToArray(),
                    exception => exception is KnowledgeExtractionValidationException
                        ? BenchmarkV2ResultCode.ContractValidationFailure
                        : null,
                    (output, codes) => HasExtractionValidationCode(codes)
                        ? BenchmarkValidationDiagnostics.ClassifyExtraction(output, testCase.Source)
                        : null,
                    knowledgeProcessor,
                    cancellationToken));
            }
        }

        if (selection is BenchmarkWorkflowSelection.All or BenchmarkWorkflowSelection.Retrieval)
        {
            foreach (var testCase in RetrievalGenerationBenchmarkV2.Cases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                outcomes.Add(await ExecuteV2CaseAsync(
                    testCase.Id,
                    "retrieval",
                    ++caseOrder,
                    collector,
                    token => retrievalItemGenerator.GenerateAsync(testCase.Request, token),
                    output => RetrievalGenerationBenchmarkV2.Score(testCase, output).ResultCodes
                        .Select(BenchmarkV2Scoring.MapRetrievalResult)
                        .ToArray(),
                    exception => exception is RetrievalItemGenerationValidationException
                        ? BenchmarkV2ResultCode.ApplicationContractFailure
                        : null,
                    (output, codes) => codes.Contains(BenchmarkV2ResultCode.ApplicationContractFailure)
                        ? BenchmarkValidationDiagnostics.ClassifyRetrieval(
                            output,
                            testCase.Request.OriginalContent,
                            testCase.Request.Concepts,
                            testCase.Request.Connections)
                        : null,
                    retrievalItemGenerator,
                    cancellationToken));
            }
        }

        if (selection is BenchmarkWorkflowSelection.All or BenchmarkWorkflowSelection.Evaluation)
        {
            foreach (var testCase in AnswerEvaluationBenchmarkV2.Cases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                outcomes.Add(await ExecuteV2CaseAsync(
                    testCase.Id,
                    "evaluation",
                    ++caseOrder,
                    collector,
                    token => answerEvaluator.EvaluateAsync(testCase.Input, allowFollowUp: false, token),
                    output => AnswerEvaluationBenchmarkV2.Score(testCase, output).Failures
                        .Select(BenchmarkV2Scoring.MapEvaluationResult)
                        .ToArray(),
                    exception => exception is InvalidAnswerEvaluationException invalid
                        ? invalid.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                            ? BenchmarkV2ResultCode.UnsupportedFactualClaim
                            : BenchmarkV2ResultCode.ContractValidationFailure
                        : null,
                    (output, codes) => HasEvaluationValidationCode(codes)
                        ? BenchmarkValidationDiagnostics.ClassifyEvaluation(
                            output,
                            testCase.Input,
                            allowFollowUp: false)
                        : null,
                    answerEvaluator,
                    cancellationToken));
            }
        }

        collector.CompleteRun();
        var workflowResults = outcomes
            .GroupBy(outcome => outcome.Workflow, StringComparer.Ordinal)
            .Select(group => new BenchmarkV2WorkflowResult(
                group.Key,
                group.Count(),
                group.Count(outcome => outcome.Passed)))
            .ToArray();
        var telemetry = BenchmarkRunTelemetryFactory.CreateV2(
            outcomes,
            selection,
            collector,
            effectiveProvider,
            lunaExperiment,
            sourceRevision);

        return new BenchmarkV2Report(
            outcomes,
            workflowResults,
            BenchmarkV2RunManifestFactory.Create(outcomes, lunaExperiment),
            lunaExperiment,
            telemetry);
    }

    private static async Task<BenchmarkV2CaseOutcome> ExecuteV2CaseAsync<TOutput>(
        string caseId,
        string workflow,
        int caseOrderIndex,
        BenchmarkTelemetryCollector collector,
        Func<CancellationToken, Task<TOutput>> execute,
        Func<TOutput, IReadOnlyList<BenchmarkV2ResultCode>> score,
        Func<Exception, BenchmarkV2ResultCode?> validationFailure,
        Func<TOutput, IReadOnlyList<BenchmarkV2ResultCode>, IReadOnlyList<BenchmarkValidationSubcode>?> classifyValidationSubcodes,
        object provider,
        CancellationToken cancellationToken)
    {
        using var scope = collector.BeginCase(workflow, caseId, caseOrderIndex, cancellationToken);
        TOutput output;
        try
        {
            output = await execute(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var mappedValidation = validationFailure(exception);
            var failure = mappedValidation ?? BenchmarkV2ResultCode.ProviderFailure;
            var outcome = CreateV2Outcome(caseId, workflow, [failure], provider);
            var providerCode = ExtractProviderCode(exception);
            var exceptionClassifications = ExtractExceptionClassifications(exception, mappedValidation, providerCode);
            var diagnostics = ExtractExceptionDiagnostics(exception, mappedValidation, providerCode);
            var exceptionSubcodes = ExtractExceptionValidationSubcodes(exception, mappedValidation);

            collector.CompleteCase(
                scope,
                passed: false,
                BenchmarkRunTelemetryFactory.ClassifyV2CaseFailures(false, outcome.ResultCodes, exceptionClassifications),
                outcome.ResultCodes,
                diagnostics,
                providerCode,
                provider,
                exceptionSubcodes);
            return outcome;
        }

        try
        {
            var codes = score(output);
            var scored = CreateV2Outcome(caseId, workflow, codes, provider);
            var validationSubcodes = classifyValidationSubcodes(output, scored.ResultCodes);
            collector.CompleteCase(
                scope,
                scored.Passed,
                BenchmarkRunTelemetryFactory.ClassifyV2CaseFailures(scored.Passed, scored.ResultCodes, null),
                scored.ResultCodes,
                [],
                terminalProviderCode: null,
                provider,
                validationSubcodes);
            return scored;
        }
        catch
        {
            var scoringFailed = CreateV2Outcome(
                caseId,
                workflow,
                [BenchmarkV2ResultCode.ScoringFailure],
                provider);
            collector.CompleteCase(
                scope,
                passed: false,
                [BenchmarkFailureClassification.Scorer],
                scoringFailed.ResultCodes,
                [BenchmarkDiagnosticFactory.ForAdjudicatedScoringConcern()],
                terminalProviderCode: null,
                provider);
            return scoringFailed;
        }
    }

    private static bool HasExtractionValidationCode(IReadOnlyList<BenchmarkV2ResultCode> codes) =>
        codes.Contains(BenchmarkV2ResultCode.ContractValidationFailure) ||
        codes.Contains(BenchmarkV2ResultCode.InvalidEvidence) ||
        codes.Contains(BenchmarkV2ResultCode.InvalidReference);

    private static bool HasEvaluationValidationCode(IReadOnlyList<BenchmarkV2ResultCode> codes) =>
        codes.Contains(BenchmarkV2ResultCode.ContractValidationFailure) ||
        codes.Contains(BenchmarkV2ResultCode.UnsupportedFactualClaim);

    private static IReadOnlyList<BenchmarkValidationSubcode>? ExtractExceptionValidationSubcodes(
        Exception exception,
        BenchmarkV2ResultCode? mappedValidation)
    {
        if (exception is InvalidAnswerEvaluationException invalid)
        {
            return
            [
                invalid.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                    ? BenchmarkValidationSubcode.UnsupportedFactualClaim
                    : BenchmarkValidationSubcode.ContractBoundsOrEnum
            ];
        }

        if (mappedValidation.HasValue)
        {
            return
            [
                mappedValidation.Value == BenchmarkV2ResultCode.UnsupportedFactualClaim
                    ? BenchmarkValidationSubcode.UnsupportedFactualClaim
                    : BenchmarkValidationSubcode.ContractBoundsOrEnum
            ];
        }

        return null;
    }

    private static string? ExtractProviderCode(Exception exception) => exception switch
    {
        KnowledgeProviderException kp => kp.Code,
        RetrievalItemProviderException rp => rp.Code,
        AnswerEvaluationProviderException ep => ep.Code,
        _ => null
    };

    private static IReadOnlyList<BenchmarkFailureClassification> ExtractExceptionClassifications(
        Exception exception,
        BenchmarkV2ResultCode? mappedValidation,
        string? providerCode)
    {
        if (exception is InvalidAnswerEvaluationException invalid)
        {
            return invalid.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                ? [BenchmarkFailureClassification.Provenance]
                : [BenchmarkFailureClassification.Validation];
        }

        if (mappedValidation.HasValue)
        {
            return mappedValidation.Value == BenchmarkV2ResultCode.UnsupportedFactualClaim
                ? [BenchmarkFailureClassification.Provenance]
                : [BenchmarkFailureClassification.Validation];
        }

        return BenchmarkRunTelemetryFactory.ClassifyFromProviderCode(providerCode);
    }

    private static IReadOnlyList<BenchmarkDiagnostic> ExtractExceptionDiagnostics(
        Exception exception,
        BenchmarkV2ResultCode? mappedValidation,
        string? providerCode)
    {
        if (exception is InvalidAnswerEvaluationException invalid)
        {
            return [BenchmarkDiagnosticFactory.ForAnswerValidation(invalid)];
        }

        if (mappedValidation.HasValue)
        {
            return
            [
                new BenchmarkDiagnostic(
                    BenchmarkDiagnosticFactory.CurrentVersion,
                    BenchmarkDiagnosticStage.ApplicationValidation,
                    BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                    "application_validation_failure",
                    "contract_violation")
            ];
        }

        return [BenchmarkDiagnosticFactory.ForProviderCode(providerCode)];
    }

    private static BenchmarkV2CaseOutcome CreateV2Outcome(
        string caseId,
        string workflow,
        IReadOnlyList<BenchmarkV2ResultCode> resultCodes,
        object provider)
    {
        var outcome = BenchmarkV2Scoring.CreateCaseOutcome(
            caseId,
            workflow,
            resultCodes,
            provider is IProviderCallDiagnostics diagnostics
                ? Math.Clamp(diagnostics.LastAttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase)
                : 0);
        return provider is IProviderCallDiagnostics metadata
            ? outcome with
            {
                ProviderUsage = ToTokenUsage(metadata.LastUsage),
                ModelSnapshot = metadata.LastModelSnapshot
            }
            : outcome;
    }

    private static BenchmarkCaseOutcome Failed(
        string caseId,
        string workflow,
        BenchmarkFailure failure,
        IReadOnlyList<BenchmarkDiagnostic> diagnostics,
        object provider) =>
        AttachProviderMetadata(new BenchmarkCaseOutcome(
            caseId,
            workflow,
            false,
            [failure],
            diagnostics), provider);

    private static BenchmarkCaseOutcome AttachProviderMetadata(
        BenchmarkCaseOutcome outcome,
        object provider) =>
        provider is IProviderCallDiagnostics diagnostics
            ? outcome with
            {
                Diagnostics = outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome),
                AttemptCount = diagnostics.LastAttemptCount,
                ProviderUsage = ToTokenUsage(diagnostics.LastUsage),
                ModelSnapshot = diagnostics.LastModelSnapshot
            }
            : outcome with
            {
                Diagnostics = outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome)
            };

    private static BenchmarkTokenUsage? ToTokenUsage(ProviderUsage? usage) =>
        usage is null ? null : new BenchmarkTokenUsage(usage.InputTokens, usage.OutputTokens);
}

public static class BenchmarkReportWriter
{
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public static void Write(BenchmarkReport report, TextWriter writer)
    {
        var manifest = BenchmarkRunManifestFactory.Create(report);
        var expectedModelIdentifier = (report.Provider ?? BenchmarkProviderSelection.Default).ModelIdentifier;
        writer.WriteLine($"manifest={JsonSerializer.Serialize(manifest, ReportJsonOptions)}");
        foreach (var outcome in report.Cases)
        {
            var safeCaseId = SyntheticBenchmarkCases.AllCaseIds.Contains(
                outcome.CaseId, StringComparer.Ordinal)
                ? outcome.CaseId
                : "unknown";
            var diagnostics = (outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome))
                .Where(IsSafeDiagnostic)
                .ToArray();
            writer.WriteLine(JsonSerializer.Serialize(new
            {
                type = "case",
                case_id = safeCaseId,
                workflow = SafeWorkflow(outcome.Workflow),
                status = outcome.Passed ? "passed" : "failed",
                attempt_count = Math.Clamp(outcome.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase),
                diagnostics,
                provider_usage = SafeUsage(outcome.ProviderUsage),
                model_snapshot = BenchmarkProviderSelection.IsSafeModelIdentifier(
                    outcome.ModelSnapshot,
                    expectedModelIdentifier)
                    ? outcome.ModelSnapshot
                    : null
            }, ReportJsonOptions));
        }

        foreach (var workflow in report.Workflows)
        {
            writer.WriteLine(
                $"aggregate workflow={SafeWorkflow(workflow.Workflow)} " +
                $"passed={Math.Clamp(workflow.Passed, 0, BenchmarkScoring.LogicalCallCount)}/" +
                $"{Math.Clamp(workflow.Cases, 0, BenchmarkScoring.LogicalCallCount)} " +
                $"required={Math.Clamp(workflow.Required, 0, BenchmarkScoring.LogicalCallCount)}");
        }

        writer.WriteLine($"release_gate={(report.Passed ? "pass" : "fail")}");
    }

    private static string SafeWorkflow(string workflow) =>
        workflow is "extraction" or "retrieval" or "evaluation" ? workflow : "unknown";

    private static BenchmarkTokenUsage? SafeUsage(BenchmarkTokenUsage? usage)
    {
        if (usage is null)
        {
            return null;
        }

        var safe = new BenchmarkTokenUsage(
            usage.InputTokens is >= 0 and <= 10_000_000 ? usage.InputTokens : null,
            usage.OutputTokens is >= 0 and <= 10_000_000 ? usage.OutputTokens : null);
        return safe.InputTokens is null && safe.OutputTokens is null
            ? null
            : safe;
    }

    private static bool IsSafeDiagnostic(BenchmarkDiagnostic diagnostic) =>
        diagnostic.Version == BenchmarkDiagnosticFactory.CurrentVersion &&
        Enum.IsDefined(diagnostic.Stage) &&
        Enum.IsDefined(diagnostic.Category) &&
        (diagnostic.Code is
            "provider_failure" or
            "provider_timeout" or
            "provider_unavailable" or
            "provider_refusal" or
            "provider_request_failed" or
            "response_schema_decode_failure" or
            "application_validation_failure" or
            "evidence_provenance_failure" or
            "semantic_key_disagreement" or
            "adjudicated_scoring_concern") &&
        (diagnostic.ValidationSubcode is null or
            "contract_violation" or
            "unsupported_factual_claim" or
            "input_limit_exceeded" or
            "request_limit_exceeded" or
            "request_budget_exhausted" or
            "invalid_input");
}
