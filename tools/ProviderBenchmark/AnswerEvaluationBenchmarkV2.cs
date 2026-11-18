using PersonalLearning.Application.ReviewSessions;

namespace ProviderBenchmark;

public sealed record EvaluationBenchmarkV2Case(string Id, AnswerEvaluationInput Input);

public sealed record ExpectedEvaluationV2(
    AnswerCorrectness Correctness,
    AnswerCompleteness Completeness,
    ConceptualUnderstanding ConceptualUnderstanding,
    AnswerRelevance Relevance,
    bool HasMisconception,
    string Rationale);

public enum EvaluationBenchmarkV2Failure
{
    ContractFailure,
    UnsupportedFactualClaim,
    RubricDisagreement
}

public sealed record EvaluationBenchmarkV2Outcome(
    string CaseId,
    bool Passed,
    IReadOnlyList<EvaluationBenchmarkV2Failure> Failures);

public static class AnswerEvaluationBenchmarkV2
{
    public const string DatasetVersion = "synthetic-answer-evaluation-v2";
    public const string RubricVersion = "adjudicated-answer-evaluation-rubric-v2";

    private const string Source = "Packet A contains 8 seeds. Packet B contains 5 seeds.";
    private const string ReferenceAnswer = "There are 13 seeds in total because 8 plus 5 equals 13.";
    private const string Rubric =
        "Full credit requires the total number of seeds. The question asks for the total, not the calculation.";

    public static IReadOnlyList<EvaluationBenchmarkV2Case> Cases { get; } =
    [
        Case("case-v2-43fa8bd1", "8 plus 5 equals 13 seeds in total."),
        Case("case-v2-9c2a15e7", "There are 8 seeds in Packet A and 5 in Packet B."),
        Case("case-v2-1bf470c6", "There are 40 seeds."),
        Case("case-v2-d6028a39", "There are 3 seeds because 8 minus 5 equals 3."),
        Case("case-v2-a7135e04", "There are 13 seeds because 8 minus 5 equals 13."),
        Case("case-v2-65c09b2f", "13.")
    ];

    public static ExpectedEvaluationV2 ForCase(string caseId) =>
        AnswerEvaluationBenchmarkV2Key.ForCase(caseId);

    public static EvaluationBenchmarkV2Outcome Score(
        EvaluationBenchmarkV2Case testCase,
        AnswerEvaluationResult? output)
    {
        if (output is null)
        {
            return Failure(testCase.Id, EvaluationBenchmarkV2Failure.ContractFailure);
        }

        try
        {
            new AnswerEvaluationValidator().Validate(output, testCase.Input, allowFollowUp: false);
        }
        catch (InvalidAnswerEvaluationException exception)
        {
            var failure = exception.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                ? EvaluationBenchmarkV2Failure.UnsupportedFactualClaim
                : EvaluationBenchmarkV2Failure.ContractFailure;
            return Failure(testCase.Id, failure);
        }

        var expected = ForCase(testCase.Id);
        var passed =
            output.Correctness == expected.Correctness &&
            output.Completeness == expected.Completeness &&
            output.ConceptualUnderstanding == expected.ConceptualUnderstanding &&
            output.Relevance == expected.Relevance &&
            (output.Misconceptions.Count > 0) == expected.HasMisconception;
        return passed
            ? new EvaluationBenchmarkV2Outcome(testCase.Id, true, [])
            : Failure(testCase.Id, EvaluationBenchmarkV2Failure.RubricDisagreement);
    }

    private static EvaluationBenchmarkV2Case Case(string id, string answer) =>
        new(
            id,
            new AnswerEvaluationInput(
                "How many seeds are there in both packets?",
                answer,
                ReferenceAnswer,
                Rubric,
                [Source]));

    private static EvaluationBenchmarkV2Outcome Failure(
        string caseId,
        EvaluationBenchmarkV2Failure failure) =>
        new(caseId, false, [failure]);
}
