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
    IAnswerEvaluator answerEvaluator)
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
                ProviderUsage = diagnostics.LastUsage,
                ModelSnapshot = diagnostics.LastModelSnapshot
            }
            : outcome with
            {
                Diagnostics = outcome.Diagnostics ?? BenchmarkDiagnosticFactory.ForOutcome(outcome)
            };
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
                attempt_count = Math.Clamp(outcome.AttemptCount, 0, BenchmarkCostPreflight.MaximumAttemptsPerCase),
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

    private static ProviderUsage? SafeUsage(ProviderUsage? usage)
    {
        if (usage is null)
        {
            return null;
        }

        var safe = new ProviderUsage(
            usage.InputTokens is >= 0 and <= 10_000_000 ? usage.InputTokens : null,
            usage.OutputTokens is >= 0 and <= 10_000_000 ? usage.OutputTokens : null,
            usage.CostUsd is >= 0 and <= 1_000 ? usage.CostUsd : null);
        return safe.InputTokens is null && safe.OutputTokens is null && safe.CostUsd is null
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
