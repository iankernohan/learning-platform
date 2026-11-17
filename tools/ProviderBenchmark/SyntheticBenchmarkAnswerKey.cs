using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Domain.Knowledge;

namespace ProviderBenchmark;

public static class SyntheticBenchmarkAnswerKey
{
    private static readonly ExpectedExtraction[] ExtractionExpectations =
    [
        One("Binary encoding", "Information represented using bits.", "Binary encoding represents information using bits."),
        One("Evaporation", "Liquid particles enter the gas phase.", "During evaporation, liquid particles enter the gas phase."),
        One("Mutex", "A mutex allows one thread at a time to access a protected section.",
            "A mutex allows one thread at a time to access a protected section."),
        One("Plate tectonics", "Earth's outer plates move relative to one another.",
            "Plate tectonics describes how Earth's outer plates move relative to one another."),
        One("Ecological niche", "A niche describes a species' role and conditions in an ecosystem.",
            "An ecological niche describes a species' role and conditions in an ecosystem."),
        One("Checksum", "A checksum is a value used to detect changes in data.",
            "A checksum is a value used to detect changes in data."),
        One("Working memory", "Working memory temporarily holds information used during a task.",
            "Working memory temporarily holds information used during a task."),
        One("Opportunity cost", "Opportunity cost is the value of the next-best option forgone.",
            "Opportunity cost is the value of the next-best option forgone."),
        One("Photosynthesis", "Plants use light energy to make sugars from water and carbon dioxide.",
            "Photosynthesis uses light energy to make sugars from water and carbon dioxide."),
        new(
            [
                new ExpectedConcept(
                    "Feedback loop",
                    "A feedback loop occurs when an output influences a later input.",
                    "A feedback loop occurs when an output influences a later input."),
                new ExpectedConcept(
                    "Temperature control",
                    "A system that regulates temperature using a feedback loop.",
                    "Temperature control is a system that regulates temperature using a feedback loop.")
            ],
            [
                new ExpectedRelationship(
                    "Temperature control",
                    "Feedback loop",
                    KnowledgeRelationshipType.Uses,
                    "Temperature control uses a feedback loop.")
            ])
    ];

    private static readonly ExpectedRetrievalItem[][] RetrievalExpectations =
    [
        Item("Recall", "Binary encoding"),
        Item("Explanation", "Evaporation"),
        Item("Application", "Mutex"),
        Item("Recall", "Plate tectonics"),
        Item("Explanation", "Ecological niche"),
        Item("Application", "Checksum"),
        Item("Recall", "Working memory"),
        Item("Explanation", "Opportunity cost"),
        Item("Application", "Photosynthesis"),
        [
            new ExpectedRetrievalItem(
                "Connection",
                ["Checksum", "Binary encoding"],
                "Checksum",
                "Binary encoding")
        ]
    ];

    private static readonly ExpectedEvaluation[] EvaluationExpectations =
        Enumerable.Range(0, 4)
            .SelectMany(_ => new[]
            {
                new ExpectedEvaluation(AnswerCorrectness.Correct, false, EvaluationAnswerKind.Correct),
                new ExpectedEvaluation(AnswerCorrectness.PartiallyCorrect, false, EvaluationAnswerKind.PartiallyCorrect),
                new ExpectedEvaluation(AnswerCorrectness.Incorrect, true, EvaluationAnswerKind.Incorrect),
                new ExpectedEvaluation(AnswerCorrectness.Incorrect, true, EvaluationAnswerKind.PlausibleMisconception),
                new ExpectedEvaluation(AnswerCorrectness.Correct, false, EvaluationAnswerKind.CorrectPoorExplanation)
            })
            .ToArray();

    private static readonly IReadOnlyDictionary<string, ExpectedExtraction> Extractions =
        SyntheticBenchmarkCases.Extraction
            .Select((testCase, index) => (testCase.Id, Expected: ExtractionExpectations[index]))
            .ToDictionary(item => item.Id, item => item.Expected, StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<string, ExpectedRetrievalItem[]> Retrievals =
        SyntheticBenchmarkCases.Retrieval
            .Select((testCase, index) => (testCase.Id, Expected: RetrievalExpectations[index]))
            .ToDictionary(item => item.Id, item => item.Expected, StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<string, ExpectedEvaluation> Evaluations =
        SyntheticBenchmarkCases.Evaluation
            .Select((testCase, index) => (testCase.Id, Expected: EvaluationExpectations[index]))
            .ToDictionary(item => item.Id, item => item.Expected, StringComparer.Ordinal);

    public static ExpectedExtraction ForExtraction(string caseId) => Extractions[caseId];

    public static IReadOnlyList<ExpectedRetrievalItem> ForRetrieval(string caseId) => Retrievals[caseId];

    public static ExpectedEvaluation ForEvaluation(string caseId) => Evaluations[caseId];

    private static ExpectedExtraction One(string name, string definition, string evidence) =>
        new([new ExpectedConcept(name, definition, evidence)], []);

    private static ExpectedRetrievalItem[] Item(string type, string conceptName) =>
        [new ExpectedRetrievalItem(type, [conceptName])];
}
