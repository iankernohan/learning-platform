using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.Ai;
using PersonalLearning.Infrastructure.Knowledge;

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
        var manifest = BenchmarkV2RunManifestFactory.Create(outcomes, report.LunaContextExperiment);
        writer.WriteLine($"manifest_v2={JsonSerializer.Serialize(manifest, ReportJsonOptions)}");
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
                attempt_count = Math.Clamp(outcome.AttemptCount, 0, BenchmarkCostPreflight.MaximumAttemptsPerCase),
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
        value is { Length: > 0 and <= 100 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') &&
        (value == OpenAiKnowledgeProcessor.Model ||
         value.StartsWith(OpenAiKnowledgeProcessor.Model + "-", StringComparison.Ordinal))
            ? value
            : null;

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
        return safe.InputTokens is null && safe.OutputTokens is null && safe.CostUsd is null ? null : safe;
    }
}
