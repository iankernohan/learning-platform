namespace ProviderBenchmark;

public static class BenchmarkV2Scoring
{
    public static BenchmarkV2CaseOutcome CreateCaseOutcome(
        string caseId,
        string workflow,
        IReadOnlyList<BenchmarkV2ResultCode> resultCodes,
        int attemptCount)
    {
        var codes = resultCodes.Distinct().Order().ToArray();
        return new BenchmarkV2CaseOutcome(
            caseId,
            workflow,
            codes.Length == 0,
            codes,
            codes.Select(CategoryFor).Distinct().Order().ToArray(),
            Math.Clamp(attemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase));
    }

    public static BenchmarkV2ResultCode MapExtractionResult(
        ExtractionBenchmarkV2ResultCode resultCode) =>
        resultCode switch
        {
            ExtractionBenchmarkV2ResultCode.ContractValidationFailure =>
                BenchmarkV2ResultCode.ContractValidationFailure,
            ExtractionBenchmarkV2ResultCode.InvalidEvidence =>
                BenchmarkV2ResultCode.InvalidEvidence,
            ExtractionBenchmarkV2ResultCode.InvalidReference =>
                BenchmarkV2ResultCode.InvalidReference,
            ExtractionBenchmarkV2ResultCode.MissingRequiredConcept =>
                BenchmarkV2ResultCode.MissingRequiredConcept,
            ExtractionBenchmarkV2ResultCode.MissingRequiredRelationship =>
                BenchmarkV2ResultCode.MissingRequiredRelationship,
            ExtractionBenchmarkV2ResultCode.UnsupportedFactualContent =>
                BenchmarkV2ResultCode.UnsupportedFactualContent,
            ExtractionBenchmarkV2ResultCode.UnadjudicatedClaim =>
                BenchmarkV2ResultCode.UnadjudicatedClaim,
            _ => throw new ArgumentOutOfRangeException(nameof(resultCode))
        };

    public static BenchmarkV2ResultCode MapRetrievalResult(
        RetrievalGenerationBenchmarkV2ResultCode resultCode) =>
        resultCode switch
        {
            RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure =>
                BenchmarkV2ResultCode.ApplicationContractFailure,
            RetrievalGenerationBenchmarkV2ResultCode.NoGoSelection =>
                BenchmarkV2ResultCode.NoGoSelection,
            RetrievalGenerationBenchmarkV2ResultCode.RedundantSelection =>
                BenchmarkV2ResultCode.RedundantSelection,
            RetrievalGenerationBenchmarkV2ResultCode.ValidButNotKeyedSelection =>
                BenchmarkV2ResultCode.ValidButNotKeyedSelection,
            RetrievalGenerationBenchmarkV2ResultCode.MissingConceptCoverage =>
                BenchmarkV2ResultCode.MissingConceptCoverage,
            _ => throw new ArgumentOutOfRangeException(nameof(resultCode))
        };

    public static BenchmarkV2ResultCode MapEvaluationResult(EvaluationBenchmarkV2Failure failure) =>
        failure switch
        {
            EvaluationBenchmarkV2Failure.ContractFailure =>
                BenchmarkV2ResultCode.ContractValidationFailure,
            EvaluationBenchmarkV2Failure.UnsupportedFactualClaim =>
                BenchmarkV2ResultCode.UnsupportedFactualClaim,
            EvaluationBenchmarkV2Failure.RubricDisagreement =>
                BenchmarkV2ResultCode.RubricDisagreement,
            _ => throw new ArgumentOutOfRangeException(nameof(failure))
        };

    private static BenchmarkV2OutcomeCategory CategoryFor(BenchmarkV2ResultCode resultCode) =>
        resultCode switch
        {
            BenchmarkV2ResultCode.ContractValidationFailure or
            BenchmarkV2ResultCode.InvalidEvidence or
            BenchmarkV2ResultCode.InvalidReference or
            BenchmarkV2ResultCode.ApplicationContractFailure or
            BenchmarkV2ResultCode.UnsupportedFactualClaim =>
                BenchmarkV2OutcomeCategory.ValidationFailure,
            BenchmarkV2ResultCode.ScoringFailure =>
                BenchmarkV2OutcomeCategory.ScoringFailure,
            BenchmarkV2ResultCode.ProviderFailure =>
                BenchmarkV2OutcomeCategory.ProviderFailure,
            _ => BenchmarkV2OutcomeCategory.AdjudicationOutcome
        };
}
