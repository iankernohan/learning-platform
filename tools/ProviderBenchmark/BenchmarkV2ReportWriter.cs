using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProviderBenchmark;

public static class BenchmarkV2ReportWriter
{
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void Write(BenchmarkV2Report report, TextWriter writer)
    {
        var outcomes = report.Cases
            .Where(outcome =>
                CaseWorkflows.TryGetValue(outcome.CaseId, out var workflow) &&
                string.Equals(workflow, outcome.Workflow, StringComparison.Ordinal))
            .Select(outcome => outcome with
            {
                ResultCodes = outcome.ResultCodes.Where(Enum.IsDefined).ToArray(),
                Categories = outcome.Categories.Where(Enum.IsDefined).ToArray()
            })
            .ToArray();
        var manifest = BenchmarkV2RunManifestFactory.Create(outcomes, report.LunaExperiment);
        writer.WriteLine($"manifest_v2={JsonSerializer.Serialize(manifest, ReportJsonOptions)}");
        if (report.Telemetry is not null)
        {
            BenchmarkTelemetrySerializer.WriteLine(
                SynchronizeTelemetryWithOutcomes(report.Telemetry, outcomes),
                writer);
        }

        foreach (var outcome in outcomes)
        {
            var categories = outcome.Categories.Select(category => category.ToString()).ToArray();
            var resultCodes = outcome.ResultCodes.Select(code => code.ToString()).ToArray();
            writer.WriteLine(JsonSerializer.Serialize(new
            {
                type = "case",
                benchmark_version = "2",
                case_id = outcome.CaseId,
                workflow = SafeWorkflow(outcome.Workflow),
                status = outcome.Passed ? "passed" : "failed",
                categories,
                result_codes = resultCodes,
                attempt_count = Math.Clamp(outcome.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase),
                model_snapshot = SafeModel(outcome.ModelSnapshot),
                provider_usage = SafeUsage(outcome.ProviderUsage)
            }, ReportJsonOptions));
        }

        foreach (var group in outcomes.GroupBy(outcome => outcome.Workflow, StringComparer.Ordinal))
        {
            var caseCount = Math.Clamp(group.Count(), 0, BenchmarkScoring.LogicalCallCount);
            var passed = Math.Clamp(group.Count(outcome => outcome.Passed), 0, caseCount);
            writer.WriteLine(
                $"aggregate benchmark_version=2 workflow={SafeWorkflow(group.Key)} " +
                $"passed={passed}/{caseCount}");
        }

        writer.WriteLine("benchmark_version=2 status=completed (scores are not a release gate)");
    }

    private static BenchmarkRunTelemetry SynchronizeTelemetryWithOutcomes(
        BenchmarkRunTelemetry telemetry,
        IReadOnlyList<BenchmarkV2CaseOutcome> outcomes)
    {
        var byKey = outcomes
            .GroupBy(o => (o.Workflow, o.CaseId))
            .ToDictionary(g => g.Key, g => g.Last());
        var expectedModel = telemetry.ProviderEnvelope.RequestedModel;
        var resolvedProvider = BenchmarkProviderSelection.TryResolve(
            telemetry.ProviderEnvelope.ProviderIdentifier,
            expectedModel,
            out var provider,
            out _)
                ? provider
                : BenchmarkProviderSelection.Default;

        var updatedCases = telemetry.Cases.Select(c =>
        {
            if (!byKey.TryGetValue((c.Workflow, c.CaseId), out var outcome))
            {
                return c;
            }

            var status = outcome.Passed
                ? BenchmarkCaseExecutionStatus.Passed
                : BenchmarkCaseExecutionStatus.Failed;
            var classifications = outcome.Passed
                ? []
                : BenchmarkRunTelemetryFactory.ClassifyV2CaseFailures(
                    false,
                    outcome.ResultCodes,
                    c.FailureClassifications);

            var (returnedModel, snapshot, snapshotStatus) = outcome.ModelSnapshot is not null &&
                !string.Equals(outcome.ModelSnapshot, c.ModelSnapshot, StringComparison.Ordinal)
                    ? BenchmarkFingerprintCalculator.ClassifyModelSnapshot(outcome.ModelSnapshot, expectedModel)
                    : (c.ReturnedModel, c.ModelSnapshot, c.SnapshotStatus);

            var attempts = c.Attempts;
            var attemptCount = c.AttemptCount;
            var retryCount = c.RetryCount;
            var caseUsage = c.Usage;
            if (attempts.Count == 0 && outcome.AttemptCount > 0)
            {
                attempts = BenchmarkRunTelemetryFactory.BuildFallbackAttemptsFromV2Outcome(outcome, resolvedProvider);
                attemptCount = attempts.Count;
                retryCount = Math.Max(0, attemptCount - 1);
                caseUsage = BenchmarkRunTelemetryFactory.AggregateAttempts(attempts, plannedCases: 1, executedCases: 1);
            }
            else if (c.Status == BenchmarkCaseExecutionStatus.Missing)
            {
                caseUsage = BenchmarkRunTelemetryFactory.AggregateAttempts(attempts, plannedCases: 1, executedCases: 1);
            }

            return c with
            {
                Status = status,
                ReturnedModel = returnedModel,
                ModelSnapshot = snapshot,
                SnapshotStatus = snapshotStatus,
                AttemptCount = attemptCount,
                RetryCount = retryCount,
                SucceededAfterRetry = status == BenchmarkCaseExecutionStatus.Passed && retryCount > 0,
                FailedAfterRetries = status == BenchmarkCaseExecutionStatus.Failed && retryCount > 0,
                V2ResultCodes = outcome.ResultCodes,
                FailureClassifications = classifications,
                Usage = caseUsage,
                Attempts = attempts,
                ValidationSubcodes = outcome.Passed ? null : c.ValidationSubcodes
            };
        }).ToArray();

        var updatedWorkflows = telemetry.Workflows.Select(w =>
        {
            var wfCases = updatedCases.Where(c => c.Workflow == w.Workflow).ToArray();
            return BenchmarkRunTelemetryFactory.BuildWorkflowSummary(
                w.Workflow,
                w.Arm,
                resolvedProvider,
                w.DatasetVersion,
                w.RubricVersion,
                w.DatasetHash,
                w.RubricHash,
                w.ScorerHash,
                w.PromptVersion,
                w.PromptHash,
                w.Envelope,
                wfCases);
        }).ToArray();

        var totalPlanned = updatedWorkflows.Length > 0
            ? updatedWorkflows.Sum(w => w.PlannedCaseCount)
            : updatedCases.Length;
        var totalExecuted = updatedWorkflows.Length > 0
            ? updatedWorkflows.Sum(w => w.ExecutedCaseCount)
            : updatedCases.Count(c => c.Status != BenchmarkCaseExecutionStatus.Missing);
        var totalMissing = updatedWorkflows.Length > 0
            ? updatedWorkflows.Sum(w => w.MissingCaseCount)
            : Math.Max(0, totalPlanned - totalExecuted);
        var allAttempts = updatedCases
            .Where(c => c.Status != BenchmarkCaseExecutionStatus.Missing)
            .SelectMany(c => c.Attempts)
            .ToArray();
        var updatedUsage = BenchmarkRunTelemetryFactory.AggregateAttempts(
            allAttempts,
            totalPlanned,
            totalExecuted);

        return telemetry with
        {
            PlannedCaseCount = totalPlanned,
            ExecutedCaseCount = totalExecuted,
            MissingCaseCount = totalMissing,
            TotalAttempts = updatedCases.Sum(c => c.AttemptCount),
            TotalRetries = updatedCases.Sum(c => c.RetryCount),
            Usage = updatedUsage,
            Workflows = updatedWorkflows,
            Cases = updatedCases
        };
    }

    private static IReadOnlyDictionary<string, string> CaseWorkflows { get; } =
        SyntheticExtractionBenchmarkV2.Cases.ToDictionary(testCase => testCase.Id, _ => "extraction", StringComparer.Ordinal)
            .Concat(RetrievalGenerationBenchmarkV2.Cases.ToDictionary(
                testCase => testCase.Id, _ => "retrieval", StringComparer.Ordinal))
            .Concat(AnswerEvaluationBenchmarkV2.Cases.ToDictionary(
                testCase => testCase.Id, _ => "evaluation", StringComparer.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static string SafeWorkflow(string workflow) =>
        workflow is "extraction" or "retrieval" or "evaluation" ? workflow : "unknown";

    private static string? SafeModel(string? value) =>
        BenchmarkProviderSelection.IsSafeModelIdentifier(value)
            ? value
            : null;

    private static BenchmarkTokenUsage? SafeUsage(BenchmarkTokenUsage? usage)
    {
        if (usage is null)
        {
            return null;
        }

        var safe = new BenchmarkTokenUsage(
            usage.InputTokens is >= 0 and <= 10_000_000 ? usage.InputTokens : null,
            usage.OutputTokens is >= 0 and <= 10_000_000 ? usage.OutputTokens : null);
        return safe.InputTokens is null && safe.OutputTokens is null ? null : safe;
    }
}
