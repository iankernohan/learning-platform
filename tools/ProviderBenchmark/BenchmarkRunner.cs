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
    LunaExperimentArm lunaExperiment = LunaExperimentArm.None)
{
    public async Task<BenchmarkReport> RunAsync(CancellationToken cancellationToken)
    {
        var outcomes = new List<BenchmarkCaseOutcome>(BenchmarkScoring.LogicalCallCount);

        foreach (var testCase in SyntheticBenchmarkCases.Extraction)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var output = await knowledgeProcessor.ExtractAsync(testCase.Request, cancellationToken);
                outcomes.Add(AttachProviderMetadata(
                    BenchmarkScoring.ScoreExtraction(testCase, output),
                    knowledgeProcessor));
            }
            catch (KnowledgeExtractionValidationException)
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "extraction",
                    BenchmarkFailure.ApplicationValidationFailure,
                    BenchmarkDiagnosticFactory.ForOutcome(new BenchmarkCaseOutcome(
                        testCase.Id, "extraction", false, [BenchmarkFailure.ApplicationValidationFailure])),
                    knowledgeProcessor));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (KnowledgeProviderException exception)
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "extraction",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(exception.Code)],
                    knowledgeProcessor));
            }
            catch
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "extraction",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(null)],
                    knowledgeProcessor));
            }
        }

        foreach (var testCase in SyntheticBenchmarkCases.Retrieval)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var output = await retrievalItemGenerator.GenerateAsync(testCase.Request, cancellationToken);
                outcomes.Add(AttachProviderMetadata(
                    BenchmarkScoring.ScoreRetrieval(testCase, output),
                    retrievalItemGenerator));
            }
            catch (RetrievalItemGenerationValidationException)
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "retrieval",
                    BenchmarkFailure.ApplicationValidationFailure,
                    [BenchmarkDiagnosticFactory.ForOutcome(new BenchmarkCaseOutcome(
                        testCase.Id, "retrieval", false, [BenchmarkFailure.ApplicationValidationFailure]))[0]],
                    retrievalItemGenerator));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (RetrievalItemProviderException exception)
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "retrieval",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(exception.Code)],
                    retrievalItemGenerator));
            }
            catch
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "retrieval",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(null)],
                    retrievalItemGenerator));
            }
        }

        foreach (var testCase in SyntheticBenchmarkCases.Evaluation)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var output = await answerEvaluator.EvaluateAsync(testCase.Input, cancellationToken);
                outcomes.Add(AttachProviderMetadata(
                    BenchmarkScoring.ScoreEvaluation(testCase, output),
                    answerEvaluator));
            }
            catch (InvalidAnswerEvaluationException exception)
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "evaluation",
                    BenchmarkFailure.ApplicationValidationFailure,
                    [BenchmarkDiagnosticFactory.ForAnswerValidation(exception)],
                    answerEvaluator));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (AnswerEvaluationProviderException exception)
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "evaluation",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(exception.Code)],
                    answerEvaluator));
            }
            catch
            {
                outcomes.Add(Failed(
                    testCase.Id,
                    "evaluation",
                    BenchmarkFailure.ProviderFailure,
                    [BenchmarkDiagnosticFactory.ForProviderCode(null)],
                    answerEvaluator));
            }
        }

        return BenchmarkScoring.EvaluateReleaseGate(outcomes);
    }

    public async Task<BenchmarkV2Report> RunV2Async(
        BenchmarkWorkflowSelection selection = BenchmarkWorkflowSelection.All,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(selection))
        {
            throw new ArgumentOutOfRangeException(nameof(selection));
        }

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
                    token => retrievalItemGenerator.GenerateAsync(testCase.Request, token),
                    output => RetrievalGenerationBenchmarkV2.Score(testCase, output).ResultCodes
                        .Select(BenchmarkV2Scoring.MapRetrievalResult)
                        .ToArray(),
                    exception => exception is RetrievalItemGenerationValidationException
                        ? BenchmarkV2ResultCode.ApplicationContractFailure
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
                    token => answerEvaluator.EvaluateAsync(testCase.Input, token),
                    output => AnswerEvaluationBenchmarkV2.Score(testCase, output).Failures
                        .Select(BenchmarkV2Scoring.MapEvaluationResult)
                        .ToArray(),
                    exception => exception is InvalidAnswerEvaluationException invalid
                        ? invalid.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                            ? BenchmarkV2ResultCode.UnsupportedFactualClaim
                            : BenchmarkV2ResultCode.ContractValidationFailure
                        : null,
                    answerEvaluator,
                    cancellationToken));
            }
        }

        var workflowResults = outcomes
            .GroupBy(outcome => outcome.Workflow, StringComparer.Ordinal)
            .Select(group => new BenchmarkV2WorkflowResult(
                group.Key,
                group.Count(),
                group.Count(outcome => outcome.Passed)))
            .ToArray();
        return new BenchmarkV2Report(
            outcomes,
            workflowResults,
            BenchmarkV2RunManifestFactory.Create(outcomes, lunaExperiment),
            lunaExperiment);
    }

    private static async Task<BenchmarkV2CaseOutcome> ExecuteV2CaseAsync<TOutput>(
        string caseId,
        string workflow,
        Func<CancellationToken, Task<TOutput>> execute,
        Func<TOutput, IReadOnlyList<BenchmarkV2ResultCode>> score,
        Func<Exception, BenchmarkV2ResultCode?> validationFailure,
        object provider,
        CancellationToken cancellationToken)
    {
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
            var failure = validationFailure(exception) ?? BenchmarkV2ResultCode.ProviderFailure;
            return CreateV2Outcome(caseId, workflow, [failure], provider);
        }

        try
        {
            return CreateV2Outcome(caseId, workflow, score(output), provider);
        }
        catch
        {
            return CreateV2Outcome(
                caseId,
                workflow,
                [BenchmarkV2ResultCode.ScoringFailure],
                provider);
        }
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
                model_snapshot = IsSafeModelIdentifier(
                    outcome.ModelSnapshot,
                    OpenAiKnowledgeProcessor.Model)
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

    private static bool IsSafeModelIdentifier(string? value, string expectedModelIdentifier) =>
        !string.IsNullOrEmpty(value) &&
        value.Length <= 100 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') &&
        (string.Equals(value, expectedModelIdentifier, StringComparison.Ordinal) ||
         value.StartsWith(expectedModelIdentifier + "-", StringComparison.Ordinal));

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
