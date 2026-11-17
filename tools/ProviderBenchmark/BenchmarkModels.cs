using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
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

public sealed record BenchmarkCaseOutcome(
    string CaseId,
    string Workflow,
    bool Passed,
    IReadOnlyList<BenchmarkFailure> Failures);

public sealed record WorkflowBenchmarkResult(
    string Workflow,
    int Cases,
    int Passed,
    int Required);

public sealed record BenchmarkReport(
    IReadOnlyList<BenchmarkCaseOutcome> Cases,
    IReadOnlyList<WorkflowBenchmarkResult> Workflows,
    bool Passed);

public sealed record CostPreflightResult(
    bool Allowed,
    string? StopReason,
    decimal EstimatedMaximumCostUsd,
    decimal InputUsdPerMillion,
    decimal OutputUsdPerMillion,
    decimal MonthlySpendUsd,
    decimal RemainingBudgetUsd,
    int LogicalCalls,
    int MaximumAttempts,
    int MaximumInputTokensPerAttempt,
    int MaximumOutputTokensPerAttempt);
