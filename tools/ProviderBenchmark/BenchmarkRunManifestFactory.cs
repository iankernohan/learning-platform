using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.ReviewSessions;
using PersonalLearning.Infrastructure.RetrievalItems;

namespace ProviderBenchmark;

public static class BenchmarkRunManifestFactory
{
    private static readonly string[] ScorerResources =
    [
        "ProviderBenchmark.BenchmarkScoring.cs",
        "PersonalLearning.Application.Knowledge.KnowledgeExtractionValidator.cs",
        "PersonalLearning.Application.RetrievalItems.RetrievalItemGenerationValidator.cs",
        "PersonalLearning.Application.ReviewSessions.AnswerEvaluationValidator.cs"
    ];

    public static BenchmarkRunManifest Create(BenchmarkReport report)
    {
        var workflows = new[]
        {
            CreateWorkflow(report, "extraction", OpenAiKnowledgeProcessor.PromptVersion,
                KnowledgeExtractionVersions.Current, OpenAiKnowledgeProcessor.Model),
            CreateWorkflow(report, "retrieval", OpenAiRetrievalItemGenerator.PromptVersion,
                RetrievalItemGenerationVersions.Current, OpenAiRetrievalItemGenerator.Model),
            CreateWorkflow(report, "evaluation", OpenAiAnswerEvaluator.PromptVersion,
                AnswerEvaluationValidator.CurrentContractVersion, OpenAiAnswerEvaluator.Model)
        };
        var outcomes = report.Cases;
        var settings = new BenchmarkRunSettings(
            BenchmarkCostPreflight.MaximumRetriesPerCase,
            BenchmarkCostPreflight.MaximumAttemptsPerCase,
            20,
            131_072,
            BenchmarkCostPreflight.MaximumRequestBytesPerAttempt,
            262_144,
            BenchmarkCostPreflight.MaximumOutputTokensPerAttempt,
            "provider-defaults",
            BenchmarkCostPreflight.MaximumBudgetUsd,
            true,
            true);
        return new BenchmarkRunManifest(
            "1",
            "SHA-256",
            Hash(SerializeDatasetMaterial()),
            Hash(SerializeRubricMaterial()),
            Hash(ScorerMaterial()),
            outcomes.Count,
            SumAttempts(outcomes),
            BenchmarkCostPreflight.MaximumAttemptCount,
            settings,
            report.Passed ? "passed" : "failed",
            workflows);
    }

    private static BenchmarkWorkflowManifest CreateWorkflow(
        BenchmarkReport report,
        string workflow,
        string promptVersion,
        string schemaVersion,
        string modelIdentifier)
    {
        var outcomes = report.Cases.Where(outcome => outcome.Workflow == workflow).ToArray();
        var summary = report.Workflows.FirstOrDefault(result => result.Workflow == workflow);
        var snapshots = outcomes.Select(outcome => outcome.ModelSnapshot)
            .Where(value => IsSafeModelIdentifier(value, modelIdentifier))
            .Select(value => value!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var usages = outcomes.Select(outcome => SafeUsage(outcome.ProviderUsage))
            .Where(usage => usage is not null)
            .Select(usage => usage!)
            .ToArray();
        var usage = usages.Length == 0
            ? null
            : new PersonalLearning.Application.Ai.ProviderUsage(
                SumReturned(usages.Select(value => value.InputTokens)),
                SumReturned(usages.Select(value => value.OutputTokens)),
                SumReturned(usages.Select(value => value.CostUsd)));
        return new BenchmarkWorkflowManifest(
            workflow,
            "openai",
            promptVersion,
            schemaVersion,
            modelIdentifier,
            snapshots,
            outcomes.Length,
            summary?.Required ?? 0,
            SumAttempts(outcomes),
            summary is not null &&
                summary.Cases == outcomes.Length &&
                summary.Passed >= summary.Required
                    ? "passed"
                    : "failed",
            usage);
    }

    private static object GetDatasetMaterial() => new
    {
        extraction = SyntheticBenchmarkCases.Extraction,
        retrieval = SyntheticBenchmarkCases.Retrieval,
        evaluation = SyntheticBenchmarkCases.Evaluation
    };

    private static object GetRubricMaterial() => new
    {
        extraction = SyntheticBenchmarkCases.Extraction.Select(testCase =>
            new { testCase.Id, Expected = SyntheticBenchmarkAnswerKey.ForExtraction(testCase.Id) }),
        retrieval = SyntheticBenchmarkCases.Retrieval.Select(testCase =>
            new { testCase.Id, Expected = SyntheticBenchmarkAnswerKey.ForRetrieval(testCase.Id) }),
        evaluation = SyntheticBenchmarkCases.Evaluation.Select(testCase =>
            new { testCase.Id, Expected = SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id) })
    };

    private static byte[] ScorerMaterial()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var resourceName in ScorerResources)
        {
            using var stream = typeof(BenchmarkRunManifestFactory).Assembly
                .GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException("Benchmark scorer fingerprint resource is unavailable.");
            writer.Write(resourceName);
            using var reader = new StreamReader(stream);
            writer.Write(HashScorerSource(reader.ReadToEnd()));
        }

        writer.Flush();
        return buffer.ToArray();
    }

    internal static byte[] HashScorerSource(string source)
    {
        var canonicalSource = source
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal);
        return SHA256.HashData(Encoding.UTF8.GetBytes(canonicalSource));
    }

    private static byte[] SerializeDatasetMaterial() =>
        JsonSerializer.SerializeToUtf8Bytes(GetDatasetMaterial());

    private static byte[] SerializeRubricMaterial() =>
        JsonSerializer.SerializeToUtf8Bytes(GetRubricMaterial());

    private static string Hash(byte[] material) =>
        Convert.ToHexString(SHA256.HashData(material)).ToLowerInvariant();

    private static int SumAttempts(IEnumerable<BenchmarkCaseOutcome> outcomes) =>
        outcomes.Sum(outcome =>
            Math.Clamp(outcome.AttemptCount, 0, BenchmarkCostPreflight.MaximumAttemptsPerCase));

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

    private static int? SumReturned(IEnumerable<int?> values)
    {
        var returned = values.Where(value => value.HasValue).Select(value => value!.Value).ToArray();
        return returned.Length == 0 ? null : returned.Sum();
    }

    private static decimal? SumReturned(IEnumerable<decimal?> values)
    {
        var returned = values.Where(value => value.HasValue).Select(value => value!.Value).ToArray();
        return returned.Length == 0 ? null : returned.Sum();
    }

    private static bool IsSafeModelIdentifier(string? value, string expectedModelIdentifier) =>
        !string.IsNullOrEmpty(value) &&
        value.Length <= 100 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') &&
        (string.Equals(value, expectedModelIdentifier, StringComparison.Ordinal) ||
         value.StartsWith(expectedModelIdentifier + "-", StringComparison.Ordinal));
}
