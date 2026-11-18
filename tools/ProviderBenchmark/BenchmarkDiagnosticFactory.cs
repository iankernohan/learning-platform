using PersonalLearning.Application.ReviewSessions;

namespace ProviderBenchmark;

public static class BenchmarkDiagnosticFactory
{
    public const string CurrentVersion = "1";

    public static IReadOnlyList<BenchmarkDiagnostic> ForOutcome(BenchmarkCaseOutcome outcome)
    {
        var diagnostics = new List<BenchmarkDiagnostic>();
        foreach (var failure in outcome.Failures)
        {
            diagnostics.Add(failure switch
            {
                BenchmarkFailure.FabricatedSourceReference or
                BenchmarkFailure.UnsupportedEvidenceAsFact =>
                    Create(
                        BenchmarkDiagnosticStage.EvidenceValidation,
                        BenchmarkDiagnosticCategory.EvidenceProvenanceFailure,
                        "evidence_provenance_failure"),
                BenchmarkFailure.MateriallyIncorrectAnswerClassifiedFullyCorrect =>
                    Create(
                        BenchmarkDiagnosticStage.Scoring,
                        BenchmarkDiagnosticCategory.AdjudicatedScoringConcern,
                        "adjudicated_scoring_concern"),
                BenchmarkFailure.ApplicationValidationFailure =>
                    Create(
                        BenchmarkDiagnosticStage.ApplicationValidation,
                        BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                        "application_validation_failure",
                        "contract_violation"),
                BenchmarkFailure.ProviderFailure =>
                    Create(
                        BenchmarkDiagnosticStage.Transport,
                        BenchmarkDiagnosticCategory.ProviderFailure,
                        "provider_failure"),
                _ => throw new ArgumentOutOfRangeException(nameof(outcome))
            });
        }

        if (!outcome.Passed && outcome.Failures.Count == 0)
        {
            diagnostics.Add(Create(
                BenchmarkDiagnosticStage.Scoring,
                BenchmarkDiagnosticCategory.SemanticKeyDisagreement,
                "semantic_key_disagreement"));
        }

        return diagnostics;
    }

    public static BenchmarkDiagnostic ForProviderCode(string? code) =>
        code switch
        {
            "response_schema_invalid" or "provider_incomplete" or "response_limit_exceeded" =>
                Create(
                    BenchmarkDiagnosticStage.ResponseDecode,
                    BenchmarkDiagnosticCategory.ResponseSchemaDecodeFailure,
                    "response_schema_decode_failure"),
            "input_limit_exceeded" or "request_limit_exceeded" or "invalid_input" =>
                Create(
                    BenchmarkDiagnosticStage.ApplicationValidation,
                    BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                    "application_validation_failure",
                    code),
            "request_budget_exhausted" =>
                Create(
                    BenchmarkDiagnosticStage.ApplicationValidation,
                    BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                    "application_validation_failure",
                    "request_budget_exhausted"),
            "provider_timeout" or "provider_unavailable" =>
                Create(
                    BenchmarkDiagnosticStage.Transport,
                    BenchmarkDiagnosticCategory.ProviderFailure,
                    code),
            "provider_refusal" or "provider_request_failed" =>
                Create(
                    BenchmarkDiagnosticStage.ProviderResponse,
                    BenchmarkDiagnosticCategory.ProviderFailure,
                    code),
            _ => Create(
                BenchmarkDiagnosticStage.Transport,
                BenchmarkDiagnosticCategory.ProviderFailure,
                "provider_failure")
        };

    public static BenchmarkDiagnostic ForAnswerValidation(InvalidAnswerEvaluationException exception) =>
        exception.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
            ? Create(
                BenchmarkDiagnosticStage.ApplicationValidation,
                BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                "application_validation_failure",
                "unsupported_factual_claim")
            : Create(
                BenchmarkDiagnosticStage.ApplicationValidation,
                BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                "application_validation_failure",
                "contract_violation");

    public static BenchmarkDiagnostic ForAdjudicatedScoringConcern() =>
        Create(
            BenchmarkDiagnosticStage.Scoring,
            BenchmarkDiagnosticCategory.AdjudicatedScoringConcern,
            "adjudicated_scoring_concern");

    public static IReadOnlyList<BenchmarkDiagnostic> ForV2Outcome(EvaluationBenchmarkV2Outcome outcome) =>
        outcome.Failures.Select(failure => failure switch
        {
            EvaluationBenchmarkV2Failure.ContractFailure =>
                Create(
                    BenchmarkDiagnosticStage.ApplicationValidation,
                    BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                    "application_validation_failure",
                    "contract_violation"),
            EvaluationBenchmarkV2Failure.UnsupportedFactualClaim =>
                Create(
                    BenchmarkDiagnosticStage.EvidenceValidation,
                    BenchmarkDiagnosticCategory.EvidenceProvenanceFailure,
                    "evidence_provenance_failure"),
            EvaluationBenchmarkV2Failure.RubricDisagreement => ForAdjudicatedScoringConcern(),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        }).ToArray();

    private static BenchmarkDiagnostic Create(
        BenchmarkDiagnosticStage stage,
        BenchmarkDiagnosticCategory category,
        string code,
        string? validationSubcode = null) =>
        new(CurrentVersion, stage, category, code, validationSubcode);
}
