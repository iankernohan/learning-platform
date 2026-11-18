using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Ai;
using PersonalLearning.Domain.Knowledge;

namespace ProviderBenchmark;

public sealed record ExtractionBenchmarkCase(string Id, KnowledgeExtractionRequest Request);

public sealed record RetrievalBenchmarkCase(string Id, RetrievalItemGenerationRequest Request);

public sealed record EvaluationBenchmarkCase(string Id, AnswerEvaluationInput Input);

public sealed record ExpectedConcept(string Name, string Definition, string Evidence);

public sealed record ExpectedRelationship(
    string FromConceptName,
    string ToConceptName,
    KnowledgeRelationshipType Type,
    string Evidence);

public sealed record ExpectedExtraction(
    IReadOnlyList<ExpectedConcept> Concepts,
    IReadOnlyList<ExpectedRelationship> Relationships);

public sealed record ExpectedRetrievalItem(
    string ExerciseType,
    IReadOnlyList<string> ConceptNames,
    string? RelationshipFromName = null,
    string? RelationshipToName = null);

public sealed record ExpectedEvaluation(
    AnswerCorrectness Correctness,
    bool MateriallyIncorrect,
    EvaluationAnswerKind Kind);

public enum EvaluationAnswerKind
{
    Correct,
    PartiallyCorrect,
    Incorrect,
    PlausibleMisconception,
    CorrectPoorExplanation
}

public enum BenchmarkFailure
{
    FabricatedSourceReference,
    UnsupportedEvidenceAsFact,
    MateriallyIncorrectAnswerClassifiedFullyCorrect,
    ApplicationValidationFailure,
    ProviderFailure
}

public enum BenchmarkDiagnosticCategory
{
    ProviderFailure,
    ResponseSchemaDecodeFailure,
    ApplicationValidationFailure,
    EvidenceProvenanceFailure,
    SemanticKeyDisagreement,
    AdjudicatedScoringConcern
}

public enum BenchmarkDiagnosticStage
{
    Transport,
    ProviderResponse,
    ResponseDecode,
    ApplicationValidation,
    EvidenceValidation,
    Scoring
}

public sealed record BenchmarkDiagnostic(
    string Version,
    BenchmarkDiagnosticStage Stage,
    BenchmarkDiagnosticCategory Category,
    string Code,
    string? ValidationSubcode);

public sealed record BenchmarkCaseOutcome(
    string CaseId,
    string Workflow,
    bool Passed,
    IReadOnlyList<BenchmarkFailure> Failures,
    IReadOnlyList<BenchmarkDiagnostic>? Diagnostics = null,
    int AttemptCount = 1,
    ProviderUsage? ProviderUsage = null,
    string? ModelSnapshot = null);

public sealed record WorkflowBenchmarkResult(
    string Workflow,
    int Cases,
    int Passed,
    int Required);

public sealed record BenchmarkReport(
    IReadOnlyList<BenchmarkCaseOutcome> Cases,
    IReadOnlyList<WorkflowBenchmarkResult> Workflows,
    bool Passed);

public sealed record BenchmarkWorkflowManifest(
    string Workflow,
    string ProviderIdentifier,
    string PromptVersion,
    string SchemaVersion,
    string ModelIdentifier,
    IReadOnlyList<string> ModelSnapshots,
    int CaseCount,
    int RequiredPasses,
    int AttemptCount,
    string Status,
    ProviderUsage? ProviderUsage);

public sealed record BenchmarkRunSettings(
    int MaximumRetriesPerCase,
    int MaximumAttemptsPerCase,
    int RequestTimeoutSeconds,
    int MaximumInputBytes,
    int MaximumRequestBytes,
    int MaximumResponseBytes,
    int MaximumOutputTokens,
    string SamplingConfiguration,
    decimal MaximumEstimatedBudgetUsd,
    bool ProviderSideHardLimitRequired,
    bool CurrentRateVerificationRequired);

public sealed record BenchmarkRunManifest(
    string ManifestVersion,
    string HashAlgorithm,
    string DatasetHash,
    string RubricHash,
    string ScorerHash,
    int CaseCount,
    int AttemptCount,
    int MaximumAttempts,
    BenchmarkRunSettings Settings,
    string Status,
    IReadOnlyList<BenchmarkWorkflowManifest> Workflows);

public sealed record CostPreflightResult(
    bool Allowed,
    string? StopReason,
    decimal EstimatedMaximumCostUsd,
    decimal InputUsdPerMillion,
    decimal OutputUsdPerMillion,
    decimal RemainingBudgetUsd,
    int LogicalCalls,
    int MaximumAttempts,
    int MaximumInputTokensPerAttempt,
    int MaximumOutputTokensPerAttempt);
