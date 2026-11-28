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

public sealed record BenchmarkTokenUsage(int? InputTokens, int? OutputTokens);

public sealed record BenchmarkCaseOutcome(
    string CaseId,
    string Workflow,
    bool Passed,
    IReadOnlyList<BenchmarkFailure> Failures,
    IReadOnlyList<BenchmarkDiagnostic>? Diagnostics = null,
    int AttemptCount = 1,
    BenchmarkTokenUsage? ProviderUsage = null,
    string? ModelSnapshot = null);

public sealed record WorkflowBenchmarkResult(
    string Workflow,
    int Cases,
    int Passed,
    int Required);

public sealed record BenchmarkReport(
    IReadOnlyList<BenchmarkCaseOutcome> Cases,
    IReadOnlyList<WorkflowBenchmarkResult> Workflows,
    bool Passed,
    BenchmarkProviderSelection? Provider = null,
    BenchmarkRunTelemetry? Telemetry = null);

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
    BenchmarkTokenUsage? ProviderUsage);

public sealed record BenchmarkRunSettings(
    int MaximumRetriesPerCase,
    int MaximumAttemptsPerCase,
    int RequestTimeoutSeconds,
    int MaximumInputBytes,
    int MaximumRequestBytes,
    int MaximumResponseBytes,
    int MaximumOutputTokens,
    string SamplingConfiguration);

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

public static class BenchmarkExecutionLimits
{
    public const int MaximumInputBytesPerAttempt = 131_072;
    public const int MaximumRequestBytesPerAttempt = 262_144;
    public const int MaximumResponseBytesPerAttempt = 262_144;
    public const int MaximumOutputTokensPerAttempt = 2_048;
    public const int MaximumRetriesPerCase = 2;
    public const int MaximumAttemptsPerCase = MaximumRetriesPerCase + 1;
    public const int MaximumAttemptCount =
        BenchmarkScoring.LogicalCallCount * MaximumAttemptsPerCase;
}

public enum BenchmarkWorkflowSelection
{
    All,
    Extraction,
    Retrieval,
    Evaluation
}

public enum BenchmarkV2OutcomeCategory
{
    ValidationFailure,
    AdjudicationOutcome,
    ScoringFailure,
    ProviderFailure
}

public enum BenchmarkV2ResultCode
{
    ContractValidationFailure,
    InvalidEvidence,
    InvalidReference,
    MissingRequiredConcept,
    MissingRequiredRelationship,
    UnsupportedFactualContent,
    UnadjudicatedClaim,
    ApplicationContractFailure,
    NoGoSelection,
    RedundantSelection,
    ValidButNotKeyedSelection,
    MissingConceptCoverage,
    UnsupportedFactualClaim,
    RubricDisagreement,
    ScoringFailure,
    ProviderFailure
}

public sealed record BenchmarkV2CaseOutcome(
    string CaseId,
    string Workflow,
    bool Passed,
    IReadOnlyList<BenchmarkV2ResultCode> ResultCodes,
    IReadOnlyList<BenchmarkV2OutcomeCategory> Categories,
    int AttemptCount,
    BenchmarkTokenUsage? ProviderUsage = null,
    string? ModelSnapshot = null);

public sealed record BenchmarkV2WorkflowResult(
    string Workflow,
    int Cases,
    int Passed);

public sealed record BenchmarkV2WorkflowManifest(
    string Workflow,
    string DatasetVersion,
    string RubricVersion,
    string DatasetHash,
    string RubricHash,
    string ScorerHash,
    string PromptVersion,
    string SchemaVersion,
    int CaseCount,
    int PassedCases,
    int AttemptCount);

public sealed record BenchmarkV2RunManifest(
    string ManifestVersion,
    string HashAlgorithm,
    int CaseCount,
    int AttemptCount,
    IReadOnlyList<BenchmarkV2WorkflowManifest> Workflows);

public sealed record BenchmarkV2Report(
    IReadOnlyList<BenchmarkV2CaseOutcome> Cases,
    IReadOnlyList<BenchmarkV2WorkflowResult> Workflows,
    BenchmarkV2RunManifest Manifest,
    LunaExperimentArm LunaExperiment = LunaExperimentArm.None,
    BenchmarkRunTelemetry? Telemetry = null);
