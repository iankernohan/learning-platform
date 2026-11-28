using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.ReviewSessions;
using PersonalLearning.Infrastructure.RetrievalItems;

namespace ProviderBenchmark;

public static class BenchmarkV2RunManifestFactory
{
    internal static readonly string[] ExtractionScorerResources =
    [
        "ProviderBenchmark.BenchmarkV2Scoring.cs",
        "ProviderBenchmark.SyntheticExtractionBenchmarkV2.cs",
        "PersonalLearning.Application.Knowledge.KnowledgeExtractionValidator.cs"
    ];

    internal static readonly string[] RetrievalScorerResources =
    [
        "ProviderBenchmark.BenchmarkV2Scoring.cs",
        "ProviderBenchmark.RetrievalGenerationBenchmarkV2.cs",
        "PersonalLearning.Application.RetrievalItems.RetrievalItemGenerationValidator.cs"
    ];

    internal static readonly string[] EvaluationScorerResources =
    [
        "ProviderBenchmark.BenchmarkV2Scoring.cs",
        "ProviderBenchmark.AnswerEvaluationBenchmarkV2.cs",
        "ProviderBenchmark.AnswerEvaluationBenchmarkV2Key.cs",
        "PersonalLearning.Application.ReviewSessions.AnswerEvaluationValidator.cs"
    ];

    public static BenchmarkV2RunManifest Create(
        IReadOnlyList<BenchmarkV2CaseOutcome> outcomes,
        LunaExperimentArm lunaExperiment = LunaExperimentArm.None)
    {
        var workflows = new List<BenchmarkV2WorkflowManifest>();
        AddWorkflow("extraction");
        AddWorkflow("retrieval");
        AddWorkflow("evaluation");

        return new BenchmarkV2RunManifest(
            "2",
            "SHA-256",
            outcomes.Count,
            SumAttempts(outcomes),
            workflows);

        void AddWorkflow(string workflow)
        {
            var workflowOutcomes = outcomes
                .Where(outcome => outcome.Workflow == workflow)
                .ToArray();
            if (workflowOutcomes.Length == 0)
            {
                return;
            }

            var caseIds = workflowOutcomes.Select(outcome => outcome.CaseId)
                .ToHashSet(StringComparer.Ordinal);
            var passed = workflowOutcomes.Count(outcome => outcome.Passed);
            workflows.Add(workflow switch
            {
                "extraction" => CreateWorkflow(
                    workflow,
                    SyntheticExtractionBenchmarkV2.DatasetVersion,
                    SyntheticExtractionBenchmarkV2.RubricVersion,
                    Hash(SerializeExtractionDataset(caseIds)),
                    Hash(SerializeExtractionRubric(caseIds)),
                    Hash(ScorerMaterial(ExtractionScorerResources)),
                    ExperimentPrompt(workflow, OpenAiKnowledgeProcessor.PromptVersion),
                    KnowledgeExtractionVersions.Current,
                    workflowOutcomes,
                    passed),
                "retrieval" => CreateWorkflow(
                    workflow,
                    RetrievalGenerationBenchmarkV2.DatasetVersion,
                    RetrievalGenerationBenchmarkV2.RubricVersion,
                    Hash(SerializeRetrievalDataset(caseIds)),
                    Hash(SerializeRetrievalRubric(caseIds)),
                    Hash(ScorerMaterial(RetrievalScorerResources)),
                    ExperimentPrompt(workflow, OpenAiRetrievalItemGenerator.PromptVersion),
                    RetrievalItemGenerationVersions.Current,
                    workflowOutcomes,
                    passed),
                "evaluation" => CreateWorkflow(
                    workflow,
                    AnswerEvaluationBenchmarkV2.DatasetVersion,
                    AnswerEvaluationBenchmarkV2.RubricVersion,
                    Hash(SerializeEvaluationDataset(caseIds)),
                    Hash(SerializeEvaluationRubric(caseIds)),
                    Hash(ScorerMaterial(EvaluationScorerResources)),
                    ExperimentPrompt(workflow, OpenAiAnswerEvaluator.PromptVersion),
                    AnswerEvaluationValidator.CurrentContractVersion,
                    workflowOutcomes,
                    passed),
                _ => throw new ArgumentOutOfRangeException(nameof(workflow))
            });
        }

        string ExperimentPrompt(string workflow, string promptVersion) =>
            LunaContextExperimentHandler.VersionFor(lunaExperiment, workflow) is { } version
                ? $"{promptVersion}+{version}"
                : promptVersion;
    }

    private static BenchmarkV2WorkflowManifest CreateWorkflow(
        string workflow,
        string datasetVersion,
        string rubricVersion,
        string datasetHash,
        string rubricHash,
        string scorerHash,
        string promptVersion,
        string schemaVersion,
        IReadOnlyList<BenchmarkV2CaseOutcome> outcomes,
        int passed) =>
        new(
            workflow,
            datasetVersion,
            rubricVersion,
            datasetHash,
            rubricHash,
            scorerHash,
            promptVersion,
            schemaVersion,
            outcomes.Count,
            passed,
            SumAttempts(outcomes));

    private static byte[] SerializeExtractionDataset(IReadOnlySet<string> caseIds) =>
        JsonSerializer.SerializeToUtf8Bytes(
            SyntheticExtractionBenchmarkV2.Cases
                .Where(testCase => caseIds.Contains(testCase.Id))
                .Select(testCase => new { testCase.Id, testCase.Source }));

    private static byte[] SerializeExtractionRubric(IReadOnlySet<string> caseIds) =>
        JsonSerializer.SerializeToUtf8Bytes(
            SyntheticExtractionBenchmarkV2.Cases
                .Where(testCase => caseIds.Contains(testCase.Id))
                .Select(testCase => new
                {
                    testCase.Id,
                    testCase.SupportedConcepts,
                    testCase.SupportedRelationships,
                    testCase.UnsupportedConcepts
                }));

    private static byte[] SerializeRetrievalDataset(IReadOnlySet<string> caseIds) =>
        JsonSerializer.SerializeToUtf8Bytes(
            RetrievalGenerationBenchmarkV2.Cases
                .Where(testCase => caseIds.Contains(testCase.Id))
                .Select(testCase => new { testCase.Id, testCase.Request }));

    private static byte[] SerializeRetrievalRubric(IReadOnlySet<string> caseIds) =>
        JsonSerializer.SerializeToUtf8Bytes(
            RetrievalGenerationBenchmarkV2.Cases
                .Where(testCase => caseIds.Contains(testCase.Id))
                .Select(testCase => new
                {
                    testCase.Id,
                    testCase.AcceptedSelections,
                    testCase.NoGoSelections,
                    testCase.RedundantCombinations,
                    testCase.RequiredConceptCoverage
                }));

    private static byte[] SerializeEvaluationDataset(IReadOnlySet<string> caseIds) =>
        JsonSerializer.SerializeToUtf8Bytes(
            AnswerEvaluationBenchmarkV2.Cases
                .Where(testCase => caseIds.Contains(testCase.Id))
                .Select(testCase => new { testCase.Id, testCase.Input }));

    private static byte[] SerializeEvaluationRubric(IReadOnlySet<string> caseIds) =>
        JsonSerializer.SerializeToUtf8Bytes(
            AnswerEvaluationBenchmarkV2.Cases
                .Where(testCase => caseIds.Contains(testCase.Id))
                .Select(testCase => new
                {
                    testCase.Id,
                    Expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id)
                }));

    private static byte[] ScorerMaterial(IReadOnlyList<string> resourceNames) =>
        ScorerMaterial(resourceNames, OpenEmbeddedResource);

    internal static string HashScorerResources(
        IReadOnlyList<string> resourceNames,
        Func<string, Stream> openResource) =>
        Hash(ScorerMaterial(resourceNames, openResource));

    internal static byte[] ScorerMaterial(
        IReadOnlyList<string> resourceNames,
        Func<string, Stream> openResource)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var resourceName in resourceNames)
        {
            using var stream = openResource(resourceName);
            writer.Write(resourceName);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            writer.Write(BenchmarkRunManifestFactory.HashScorerSource(reader.ReadToEnd()));
        }

        writer.Flush();
        return buffer.ToArray();
    }

    private static Stream OpenEmbeddedResource(string resourceName) =>
        typeof(BenchmarkV2RunManifestFactory).Assembly
            .GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("V2 benchmark scorer fingerprint resource is unavailable.");

    private static int SumAttempts(IEnumerable<BenchmarkV2CaseOutcome> outcomes) =>
        outcomes.Sum(outcome =>
            Math.Clamp(outcome.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase));

    private static string Hash(byte[] material) =>
        Convert.ToHexString(SHA256.HashData(material)).ToLowerInvariant();
}
