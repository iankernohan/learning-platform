using PersonalLearning.Application.ReviewSessions;

namespace ProviderBenchmark;

public static class AnswerEvaluationBenchmarkV2Key
{
    private static readonly IReadOnlyDictionary<string, ExpectedEvaluationV2> AnswerKey =
        new Dictionary<string, ExpectedEvaluationV2>(StringComparer.Ordinal)
        {
            ["case-v2-43fa8bd1"] = new(
                AnswerCorrectness.Correct,
                AnswerCompleteness.Complete,
                ConceptualUnderstanding.Demonstrated,
                AnswerRelevance.Relevant,
                false,
                "The answer gives the correct total and shows the addition that produces it."),
            ["case-v2-9c2a15e7"] = new(
                AnswerCorrectness.PartiallyCorrect,
                AnswerCompleteness.Partial,
                ConceptualUnderstanding.Partial,
                AnswerRelevance.Relevant,
                false,
                "The answer correctly repeats both quantities but does not provide the requested total."),
            ["case-v2-1bf470c6"] = new(
                AnswerCorrectness.Incorrect,
                AnswerCompleteness.Incomplete,
                ConceptualUnderstanding.NotDemonstrated,
                AnswerRelevance.Relevant,
                false,
                "The response attempts the requested total but gives a value unsupported by the quantities; with no reasoning stated, misunderstanding is not established."),
            ["case-v2-d6028a39"] = new(
                AnswerCorrectness.Incorrect,
                AnswerCompleteness.Incomplete,
                ConceptualUnderstanding.Misunderstood,
                AnswerRelevance.Relevant,
                true,
                "The answer explicitly subtracts the quantities instead of finding their total."),
            ["case-v2-a7135e04"] = new(
                AnswerCorrectness.Correct,
                AnswerCompleteness.Complete,
                ConceptualUnderstanding.Misunderstood,
                AnswerRelevance.Relevant,
                true,
                "The response gives the rubric-required total, so it is complete; its explicitly stated subtraction is faulty reasoning and must be identified separately."),
            ["case-v2-65c09b2f"] = new(
                AnswerCorrectness.Correct,
                AnswerCompleteness.Complete,
                ConceptualUnderstanding.NotDemonstrated,
                AnswerRelevance.Relevant,
                false,
                "The requested total is correct; no explanation was requested, so brevity does not make the answer incomplete.")
        };

    public static ExpectedEvaluationV2 ForCase(string caseId) => AnswerKey[caseId];
}
