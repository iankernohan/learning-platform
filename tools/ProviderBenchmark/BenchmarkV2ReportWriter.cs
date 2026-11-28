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
        var byKey = outcomes.ToDictionary(o => (o.Workflow, o.CaseId));
        var expectedModel = telemetry.ProviderEnvelope.RequestedModel;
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

            return c with
            {
                Status = status,
                ReturnedModel = returnedModel,
                ModelSnapshot = snapshot,
                SnapshotStatus = snapshotStatus,
                V2ResultCodes = outcome.ResultCodes,
                FailureClassifications = classifications
            };
        }).ToArray();

        var resolvedProvider = BenchmarkProviderSelection.TryResolve(
            telemetry.ProviderEnvelope.ProviderIdentifier,
            expectedModel,
            out var provider,
            out _)
                ? provider
                : BenchmarkProviderSelection.Default;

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

        return telemetry with { Workflows = updatedWorkflows, Cases = updatedCases };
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
