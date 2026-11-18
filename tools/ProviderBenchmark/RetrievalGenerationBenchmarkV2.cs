using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;

namespace ProviderBenchmark;

public static class RetrievalGenerationBenchmarkV2
{
    public const string DatasetVersion = "synthetic-retrieval-v2";
    public const string RubricVersion = "retrieval-selection-utility-v2";

    public static IReadOnlyList<RetrievalGenerationBenchmarkV2Case> Cases { get; } =
        CreateCases();

    public static RetrievalGenerationBenchmarkV2Outcome Score(
        RetrievalGenerationBenchmarkV2Case testCase,
        RetrievalItemGenerationContract? output)
    {
        var codes = new HashSet<RetrievalGenerationBenchmarkV2ResultCode>();
        try
        {
            new RetrievalItemGenerationValidator().Validate(
                output,
                testCase.Request.OriginalContent,
                testCase.Request.Concepts,
                testCase.Request.Connections);
        }
        catch (RetrievalItemGenerationValidationException)
        {
            return Outcome(testCase.Id, [RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure]);
        }

        var conceptsById = testCase.Request.Concepts.ToDictionary(concept => concept.Id);
        var connectionsById = testCase.Request.Connections.ToDictionary(connection => connection.Id);
        var actual = output!.Items
            .Select(item =>
            {
                var relationship = item.RelationshipId is Guid relationshipId
                    ? connectionsById[relationshipId]
                    : null;
                return new RetrievalGenerationBenchmarkV2Selection(
                    item.ExerciseType,
                    item.ConceptIds.Select(id => conceptsById[id].Name).ToArray(),
                    relationship?.Type,
                    relationship is null ? null : conceptsById[relationship.FromConceptId].Name,
                    relationship is null ? null : conceptsById[relationship.ToConceptId].Name);
            })
            .Select(SelectionKey)
            .ToArray();
        var actualSet = actual.ToHashSet(StringComparer.Ordinal);
        var accepted = testCase.AcceptedSelections
            .Select(SelectionKey)
            .ToHashSet(StringComparer.Ordinal);
        var noGo = testCase.NoGoSelections
            .Select(SelectionKey)
            .ToHashSet(StringComparer.Ordinal);

        if (testCase.RedundantCombinations.Any(combination =>
                combination.All(item => actualSet.Contains(SelectionKey(item)))))
        {
            codes.Add(RetrievalGenerationBenchmarkV2ResultCode.RedundantSelection);
        }

        if (actual.Any(noGo.Contains))
        {
            codes.Add(RetrievalGenerationBenchmarkV2ResultCode.NoGoSelection);
        }

        if (actual.Any(key => !accepted.Contains(key) && !noGo.Contains(key)))
        {
            codes.Add(RetrievalGenerationBenchmarkV2ResultCode.ValidButNotKeyedSelection);
        }

        var coveredConcepts = output.Items
            .SelectMany(item => item.ConceptIds)
            .Select(id => Normalize(conceptsById[id].Name))
            .ToHashSet(StringComparer.Ordinal);
        if (testCase.RequiredConceptCoverage.Any(name => !coveredConcepts.Contains(Normalize(name))))
        {
            codes.Add(RetrievalGenerationBenchmarkV2ResultCode.MissingConceptCoverage);
        }

        return Outcome(testCase.Id, codes);
    }

    private static IReadOnlyList<RetrievalGenerationBenchmarkV2Case> CreateCases()
    {
        var binary = Concept(
            1,
            "Binary encoding",
            "Information represented using bits.",
            "Binary encoding represents information using bits.");
        var evaporation = Concept(
            2,
            "Evaporation",
            "Liquid particles enter the gas phase.",
            "During evaporation, liquid particles enter the gas phase.",
            "A shallow puddle becomes water vapour on a warm day.");
        var mutex = Concept(
            3,
            "Mutex",
            "A mutex allows one thread at a time to access a protected section.",
            "A mutex allows one thread at a time to access a protected section.",
            "Two threads request the same protected section.");
        var checksum = Concept(
            4,
            "Checksum",
            "A checksum is a value used to detect changes in data.",
            "A checksum is a value used to detect changes in data.",
            "A stored file is checked after it is copied.");
        var feedback = Concept(
            5,
            "Feedback loop",
            "An output influences a later input.",
            "A feedback loop occurs when an output influences a later input.");
        var temperature = Concept(
            6,
            "Temperature control",
            "A system regulates temperature using a feedback loop.",
            "Temperature control is a system that regulates temperature using a feedback loop.");
        var sharedResource = Concept(
            7,
            "Shared resource",
            "A shared resource can be accessed by multiple threads.",
            "A mutex protects a shared resource by allowing one thread at a time to access it.");

        var checksumUsesBinary = Connection(
            1,
            checksum,
            binary,
            "A checksum uses binary encoding to summarize data and detect changes.");
        var temperatureUsesFeedback = Connection(
            2,
            temperature,
            feedback,
            "Temperature control uses a feedback loop.");
        var mutexProtectsResource = Connection(
            3,
            mutex,
            sharedResource,
            "A mutex protects a shared resource by allowing one thread at a time to access it.",
            KnowledgeRelationshipType.RelatedTo);

        return
        [
            CreateCase(
                "case-v2-retrieval-01",
                [binary],
                [],
                [Item("Recall", "Binary encoding"), Item("Explanation", "Binary encoding")],
                [Item("Application", "Binary encoding")],
                [[Item("Recall", "Binary encoding"), Item("Explanation", "Binary encoding")]],
                ["Binary encoding"]),
            CreateCase(
                "case-v2-retrieval-02",
                [evaporation],
                [],
                [Item("Explanation", "Evaporation"), Item("Application", "Evaporation")],
                [Item("Recall", "Evaporation")],
                [],
                ["Evaporation"]),
            CreateCase(
                "case-v2-retrieval-03",
                [mutex],
                [],
                [Item("Application", "Mutex"), Item("Recall", "Mutex")],
                [],
                [],
                ["Mutex"]),
            CreateCase(
                "case-v2-retrieval-04",
                [binary, checksum],
                [checksumUsesBinary],
                [
                    ConnectionItem("Checksum", "Binary encoding"),
                    Item("Recall", "Checksum"),
                    Item("Recall", "Binary encoding")
                ],
                [Item("Connection", "Checksum", "Binary encoding")],
                [],
                ["Checksum", "Binary encoding"]),
            CreateCase(
                "case-v2-retrieval-05",
                [feedback, temperature],
                [temperatureUsesFeedback],
                [
                    ConnectionItem("Temperature control", "Feedback loop"),
                    Item("Recall", "Temperature control"),
                    Item("Recall", "Feedback loop")
                ],
                [],
                [],
                ["Temperature control", "Feedback loop"]),
            CreateCase(
                "case-v2-retrieval-06",
                [mutex, sharedResource],
                [mutexProtectsResource],
                [
                    ConnectionItem("Mutex", "Shared resource", KnowledgeRelationshipType.RelatedTo),
                    Item("Recall", "Mutex"),
                    Item("Recall", "Shared resource")
                ],
                [],
                [],
                ["Mutex", "Shared resource"])
        ];
    }

    private static RetrievalGenerationBenchmarkV2Case CreateCase(
        string id,
        IReadOnlyList<ApprovedRetrievalConcept> concepts,
        IReadOnlyList<ApprovedRetrievalConnection> connections,
        IReadOnlyList<RetrievalGenerationBenchmarkV2Selection> acceptedSelections,
        IReadOnlyList<RetrievalGenerationBenchmarkV2Selection> noGoSelections,
        IReadOnlyList<IReadOnlyList<RetrievalGenerationBenchmarkV2Selection>> redundantCombinations,
        IReadOnlyList<string> requiredConceptCoverage)
    {
        var source = string.Join(
            ' ',
            concepts.SelectMany(concept => new[] { concept.Evidence, concept.ApplicationEvidence })
                .Where(evidence => evidence is not null)
                .Concat(connections.Select(connection => connection.Evidence))
                .Distinct(StringComparer.Ordinal));
        return new RetrievalGenerationBenchmarkV2Case(
            id,
            new RetrievalItemGenerationRequest(
                GuidFrom(1000 + CasesIndex(id)),
                source,
                concepts,
                connections),
            acceptedSelections,
            noGoSelections,
            redundantCombinations,
            requiredConceptCoverage);
    }

    private static int CasesIndex(string id) =>
        int.Parse(id[^2..], System.Globalization.CultureInfo.InvariantCulture);

    private static ApprovedRetrievalConcept Concept(
        int id,
        string name,
        string definition,
        string evidence,
        string? applicationEvidence = null) =>
        new(GuidFrom(id), name, definition, null, evidence, applicationEvidence);

    private static ApprovedRetrievalConnection Connection(
        int id,
        ApprovedRetrievalConcept from,
        ApprovedRetrievalConcept to,
        string evidence,
        KnowledgeRelationshipType type = KnowledgeRelationshipType.Uses) =>
        new(GuidFrom(2000 + id), from.Id, to.Id, type, evidence);

    private static RetrievalGenerationBenchmarkV2Selection Item(string type, params string[] concepts) =>
        new(type, concepts);

    private static RetrievalGenerationBenchmarkV2Selection ConnectionItem(
        string from,
        string to,
        KnowledgeRelationshipType type = KnowledgeRelationshipType.Uses) =>
        new("Connection", [from, to], type, from, to);

    private static string SelectionKey(RetrievalGenerationBenchmarkV2Selection item) =>
        $"{Normalize(item.ExerciseType)}\0{string.Join('\0', item.ConceptNames.Select(Normalize).Order(StringComparer.Ordinal))}" +
        $"\0{Normalize(item.RelationshipType?.ToString() ?? string.Empty)}" +
        $"\0{Normalize(item.RelationshipFromName ?? string.Empty)}\0{Normalize(item.RelationshipToName ?? string.Empty)}";

    private static string Normalize(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    private static Guid GuidFrom(int number) =>
        Guid.Parse($"00000000-0000-0000-0000-{number:D12}");

    private static RetrievalGenerationBenchmarkV2Outcome Outcome(
        string id,
        IEnumerable<RetrievalGenerationBenchmarkV2ResultCode> codes)
    {
        var resultCodes = codes.Order().ToArray();
        return new RetrievalGenerationBenchmarkV2Outcome(id, resultCodes.Length == 0, resultCodes);
    }
}

public sealed record RetrievalGenerationBenchmarkV2Case(
    string Id,
    RetrievalItemGenerationRequest Request,
    IReadOnlyList<RetrievalGenerationBenchmarkV2Selection> AcceptedSelections,
    IReadOnlyList<RetrievalGenerationBenchmarkV2Selection> NoGoSelections,
    IReadOnlyList<IReadOnlyList<RetrievalGenerationBenchmarkV2Selection>> RedundantCombinations,
    IReadOnlyList<string> RequiredConceptCoverage);

public sealed record RetrievalGenerationBenchmarkV2Selection(
    string ExerciseType,
    IReadOnlyList<string> ConceptNames,
    KnowledgeRelationshipType? RelationshipType = null,
    string? RelationshipFromName = null,
    string? RelationshipToName = null);

public enum RetrievalGenerationBenchmarkV2ResultCode
{
    ApplicationContractFailure,
    NoGoSelection,
    RedundantSelection,
    ValidButNotKeyedSelection,
    MissingConceptCoverage
}

public sealed record RetrievalGenerationBenchmarkV2Outcome(
    string CaseId,
    bool Passed,
    IReadOnlyList<RetrievalGenerationBenchmarkV2ResultCode> ResultCodes);
