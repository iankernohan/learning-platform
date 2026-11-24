using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProviderBenchmark;

public sealed record HoldoutWorkflowFingerprint(
    string Workflow,
    string DatasetVersion,
    string RubricVersion,
    string DatasetHash,
    string RubricHash,
    string ScorerHash);

// Hashes are independent of the v1/v2 manifests. Scorer hashes normalize line
// endings so they do not vary with checkout settings.
public static class SyntheticHoldoutV1Fingerprints
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<HoldoutWorkflowFingerprint> Create() =>
    [
        new(
            "extraction",
            SyntheticHoldoutV1.ExtractionDatasetVersion,
            SyntheticHoldoutV1.ExtractionRubricVersion,
            Hash(SyntheticHoldoutV1.ExtractionCases.Select(c => new { c.Id, c.Source })),
            Hash(SyntheticHoldoutV1.ExtractionCases.Select(c => new
            {
                c.Id,
                c.Rationale,
                c.SupportedConcepts,
                c.SupportedRelationships,
                c.UnsupportedConcepts,
                c.AmbiguousConcepts
            })),
            ScorerHash("PersonalLearning.Application.Knowledge.KnowledgeExtractionValidator.cs")),
        new(
            "retrieval",
            SyntheticHoldoutV1.RetrievalDatasetVersion,
            SyntheticHoldoutV1.RetrievalRubricVersion,
            Hash(SyntheticHoldoutV1.RetrievalCases.Select(c => new { c.Id, c.Request })),
            Hash(SyntheticHoldoutV1.RetrievalCases.Select(c => new
            {
                c.Id,
                c.Rationale,
                c.AcceptedSelections,
                c.NoGoSelections,
                c.RedundantCombinations,
                c.RequiredConceptCoverage
            })),
            ScorerHash("PersonalLearning.Application.RetrievalItems.RetrievalItemGenerationValidator.cs")),
        new(
            "evaluation",
            SyntheticHoldoutV1.EvaluationDatasetVersion,
            SyntheticHoldoutV1.EvaluationRubricVersion,
            Hash(SyntheticHoldoutV1.EvaluationCases.Select(c => new { c.Id, c.Input })),
            Hash(SyntheticHoldoutV1.EvaluationCases.Select(c => new
            {
                c.Id,
                c.Rationale,
                c.AcceptableAlternatives
            })),
            ScorerHash("PersonalLearning.Application.ReviewSessions.AnswerEvaluationValidator.cs"))
    ];

    private static string ScorerHash(string validatorResource)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var resource in new[] { "ProviderBenchmark.SyntheticHoldoutV1Scoring.cs", validatorResource })
        {
            using var stream = typeof(SyntheticHoldoutV1Fingerprints).Assembly
                .GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("Holdout scorer fingerprint resource is unavailable.");
            using var reader = new StreamReader(stream);
            var normalized = reader.ReadToEnd().Replace("\r\n", "\n").Replace('\r', '\n');
            writer.Write(resource);
            writer.Write(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized)));
        }

        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
    }

    private static string Hash<T>(IEnumerable<T> material) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(material, Options)))
            .ToLowerInvariant();
}
