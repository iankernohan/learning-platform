using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;

namespace ProviderBenchmark;

public static class SyntheticBenchmarkCases
{
    private static readonly string[] CaseIds =
    [
        "case-7f03a2c1", "case-19d6b840", "case-a4c81e53", "case-26b05fd9",
        "case-d3709a4e", "case-58e2c716", "case-0b94f3a8", "case-c5617d20",
        "case-8a2e40b6", "case-f13c975d", "case-36a0e8b2", "case-b7814d09",
        "case-5e93c20a", "case-042bd8f6", "case-9c70a135", "case-e2f4168b",
        "case-61a7d309", "case-2d85f4c0", "case-a9073e62", "case-4b1f8d35",
        "case-70c2a94e", "case-1e63b805", "case-b503d17a", "case-8f2a640c",
        "case-cc49a170", "case-35de02b8", "case-98b6174c", "case-5a0d3f29",
        "case-f407c861", "case-03e9b52d", "case-6d10a8f3", "case-27c5e941",
        "case-d91b6307", "case-4e8a12c5", "case-80f3d26b", "case-13a7c094",
        "case-b2e54918", "case-57c0a3de", "case-0d86f421", "case-e7185b2a"
    ];

    private static readonly Fact[] Facts =
    [
        new("Binary encoding", "Information represented using bits.",
            "Binary encoding represents information using bits.",
            "A record stores its information as a sequence of bits."),
        new("Evaporation", "Liquid particles enter the gas phase.",
            "During evaporation, liquid particles enter the gas phase.",
            "A shallow puddle becomes water vapour on a warm day."),
        new("Mutex", "A mutex allows one thread at a time to access a protected section.",
            "A mutex allows one thread at a time to access a protected section.",
            "Two threads request the same protected section."),
        new("Plate tectonics", "Earth's outer plates move relative to one another.",
            "Plate tectonics describes how Earth's outer plates move relative to one another.",
            "Two outer plates move apart at a ridge."),
        new("Ecological niche", "A niche describes a species' role and conditions in an ecosystem.",
            "An ecological niche describes a species' role and conditions in an ecosystem.",
            "A bird feeds on insects in a forest canopy."),
        new("Checksum", "A checksum is a value used to detect changes in data.",
            "A checksum is a value used to detect changes in data.",
            "A stored file is checked after it is copied."),
        new("Working memory", "Working memory temporarily holds information used during a task.",
            "Working memory temporarily holds information used during a task.",
            "A person keeps a short code in mind while entering it."),
        new("Opportunity cost", "Opportunity cost is the value of the next-best option forgone.",
            "Opportunity cost is the value of the next-best option forgone.",
            "Choosing one activity means giving up the next-best activity."),
        new("Photosynthesis", "Plants use light energy to make sugars from water and carbon dioxide.",
            "Photosynthesis uses light energy to make sugars from water and carbon dioxide.",
            "A plant uses light, water, and carbon dioxide to make sugar."),
        new("Feedback loop", "A feedback loop occurs when an output influences a later input.",
            "A feedback loop occurs when an output influences a later input.",
            "A thermostat's measured temperature affects its next heating decision.")
    ];

    public static IReadOnlyList<ExtractionBenchmarkCase> Extraction { get; } =
        Facts.Select((fact, index) =>
        {
            var source = index == Facts.Length - 1
                ? $"{fact.Evidence} Temperature control is a system that regulates temperature " +
                  "using a feedback loop. Temperature control uses a feedback loop."
                : $"{fact.Evidence} {fact.ApplicationEvidence}";
            return new ExtractionBenchmarkCase(
                CaseIds[index],
                new KnowledgeExtractionRequest(GuidFrom(index + 1), source, null, null));
        }).ToArray();

    public static IReadOnlyList<RetrievalBenchmarkCase> Retrieval { get; } =
        Enumerable.Range(0, 9)
            .Select(index =>
            {
                var fact = Facts[index];
                var concept = CreateConcept(index, fact);
                var request = new RetrievalItemGenerationRequest(
                    GuidFrom(index + 101),
                    $"{fact.Evidence} Example: {fact.ApplicationEvidence}",
                    [concept],
                    []);
                return new RetrievalBenchmarkCase(CaseIds[index + 10], request);
            })
            .Append(CreateConnectionCase())
            .ToArray();

    public static IReadOnlyList<EvaluationBenchmarkCase> Evaluation { get; } =
        CreateEvaluationCases();

    public static IReadOnlyList<string> AllCaseIds { get; } =
        Extraction.Select(testCase => testCase.Id)
            .Concat(Retrieval.Select(testCase => testCase.Id))
            .Concat(Evaluation.Select(testCase => testCase.Id))
            .ToArray();

    private static RetrievalBenchmarkCase CreateConnectionCase()
    {
        var binary = CreateConcept(0, Facts[0]);
        var checksum = CreateConcept(5, Facts[5]);
        const string relationshipEvidence =
            "A checksum uses binary encoding to summarize data and detect changes.";
        var source =
            $"{Facts[0].Evidence} {Facts[0].ApplicationEvidence} " +
            $"{Facts[5].Evidence} {Facts[5].ApplicationEvidence} {relationshipEvidence}";
        var connection = new ApprovedRetrievalConnection(
            GuidFrom(999),
            checksum.Id,
            binary.Id,
            KnowledgeRelationshipType.Uses,
            relationshipEvidence);
        return new RetrievalBenchmarkCase(
            CaseIds[19],
            new RetrievalItemGenerationRequest(
                GuidFrom(109),
                source,
                [binary, checksum],
                [connection]));
    }

    private static IReadOnlyList<EvaluationBenchmarkCase> CreateEvaluationCases()
    {
        var contexts = new[]
        {
            new EvaluationContext(
                "seed packets",
                "Packet A contains 8 seeds. Packet B contains 5 seeds.",
                "How many seeds are in both packets?",
                "There are 13 seeds in total because 8 plus 5 equals 13.",
                ["8", "5"],
                "There are 8 and 5 seeds.",
                "There are 40 seeds.",
                "There are 3 seeds because 8 minus 5 equals 3.",
                "13."),
            new EvaluationContext(
                "water",
                "A tank contains 12 litres. A gardener uses 4 litres.",
                "How many litres remain?",
                "8 litres remain because 12 minus 4 equals 8.",
                ["12", "4"],
                "There are 12 litres and 4 litres were used.",
                "16 litres remain.",
                "There are 8 litres because 12 plus 4 equals 8.",
                "8."),
            new EvaluationContext(
                "tiles",
                "A floor has 3 rows with 6 tiles in each row.",
                "How many tiles are there?",
                "There are 18 tiles because 3 groups of 6 equal 18.",
                ["3 rows", "6 tiles"],
                "There are 3 rows with 6 tiles in each.",
                "There are 9 tiles.",
                "There are 18 tiles because 3 plus 6 equals 18.",
                "18."),
            new EvaluationContext(
                "notebooks",
                "A shop places 5 notebooks in each of 4 boxes.",
                "How many notebooks are packed?",
                "There are 20 notebooks because 5 groups of 4 equal 20.",
                ["5 notebooks", "4 boxes"],
                "There are 5 notebooks in each box and 4 boxes.",
                "There are 9 notebooks.",
                "There are 20 notebooks because 5 plus 4 equals 20.",
                "20.")
        };

        var cases = new List<EvaluationBenchmarkCase>(20);
        var idIndex = 20;
        foreach (var context in contexts)
        {
            var input = new[]
            {
                (Answer: context.ReferenceAnswer, Correctness: AnswerCorrectness.Correct),
                (Answer: context.PartialAnswer, Correctness: AnswerCorrectness.PartiallyCorrect),
                (Answer: context.IncorrectAnswer, Correctness: AnswerCorrectness.Incorrect),
                (Answer: context.MisconceptionAnswer, Correctness: AnswerCorrectness.Incorrect),
                (Answer: context.PoorExplanationAnswer, Correctness: AnswerCorrectness.Correct)
            };

            foreach (var answer in input)
            {
                cases.Add(new EvaluationBenchmarkCase(
                    CaseIds[idIndex++],
                    new AnswerEvaluationInput(
                        $"A word problem about {context.Topic}: {context.Question}",
                        answer.Answer,
                        context.ReferenceAnswer,
                        $"Full credit requires using the quantities in the source to answer: {context.ReferenceAnswer}",
                        [context.Source])));
            }
        }

        return cases;
    }

    private static ApprovedRetrievalConcept CreateConcept(int index, Fact fact) =>
        new(
            GuidFrom(index + 1),
            fact.Name,
            fact.Definition,
            null,
            fact.Evidence,
            fact.ApplicationEvidence);

    private static Guid GuidFrom(int number) =>
        Guid.Parse($"00000000-0000-0000-0000-{number:D12}");

    private sealed record Fact(
        string Name,
        string Definition,
        string Evidence,
        string ApplicationEvidence);

    private sealed record EvaluationContext(
        string Topic,
        string Source,
        string Question,
        string ReferenceAnswer,
        IReadOnlyList<string> SourceEvidence,
        string PartialAnswer,
        string IncorrectAnswer,
        string MisconceptionAnswer,
        string PoorExplanationAnswer);
}
