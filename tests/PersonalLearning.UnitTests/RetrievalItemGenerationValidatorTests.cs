using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.UnitTests;

public sealed class RetrievalItemGenerationValidatorTests
{
    private const string SourceText =
        "Neural networks learn patterns. Backpropagation adjusts weights.";

    private static readonly ApprovedRetrievalConcept[] Concepts =
    [
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Neural network", "A model that learns patterns.", null, "Neural networks learn patterns."),
        new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "Backpropagation", "An algorithm for adjusting weights.", null, "Backpropagation adjusts weights.")
    ];

    [Theory]
    [InlineData("Recall")]
    [InlineData("Explanation")]
    [InlineData("Application")]
    public void ValidateAcceptsSupportedSingleConceptExerciseTypes(string exerciseType)
    {
        new RetrievalItemGenerationValidator().Validate(
            Contract(Item(exerciseType, Provenance(Concepts[0]))),
            SourceText,
            Concepts);
    }

    [Fact]
    public void ValidateAcceptsConnectionGroundedInMultipleApprovedConcepts()
    {
        var item = Item(
            "Connection",
            Provenance(Concepts[0]),
            Provenance(Concepts[1]));

        new RetrievalItemGenerationValidator().Validate(Contract(item), SourceText, Concepts);
    }

    [Theory]
    [MemberData(nameof(InvalidContracts))]
    public void ValidateRejectsInvalidContractOrUngroundedContent(
        RetrievalItemGenerationContract contract)
    {
        Assert.Throws<RetrievalItemGenerationValidationException>(
            () => new RetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts));
    }

    [Fact]
    public async Task UnavailableGeneratorFailsClosed()
    {
        var generator = new UnavailableRetrievalItemGenerator();

        await Assert.ThrowsAsync<RetrievalItemGeneratorUnavailableException>(() =>
            generator.GenerateAsync(
                new RetrievalItemGenerationRequest(Guid.NewGuid(), SourceText, Concepts),
                CancellationToken.None));
    }

    public static IEnumerable<object[]> InvalidContracts()
    {
        var valid = Contract(Item("Recall", Provenance(Concepts[0])));
        yield return [valid with { Version = "2.0" }];
        yield return [Contract(Item("Other", Provenance(Concepts[0])))];
        yield return [Contract(Item("0", Provenance(Concepts[0])))];
        yield return [Contract(Item("Recall", new GeneratedRetrievalEvidence(Guid.NewGuid(), Concepts[0].Evidence)))];
        yield return [Contract(Item("Recall", Provenance(Concepts[0]) with { Evidence = "not in source" }))];
        yield return
        [
            Contract(Item(
                "Recall",
                new GeneratedRetrievalEvidence(Concepts[0].Id, "Backpropagation")))
        ];
        yield return [Contract(Item("Recall", Provenance(Concepts[0])) with { Prompt = new string('p', 2_001) })];
        yield return
        [
            Contract(Item("Recall", Provenance(Concepts[0])) with
            {
                ReferenceAnswer = "The moon is made of cheese."
            })
        ];
        yield return
        [
            Contract(Item("Recall", Provenance(Concepts[0])) with
            {
                EvaluationRubric = "Look for an unrelated answer."
            })
        ];
        yield return
        [
            Contract(Item("Recall", Provenance(Concepts[0])) with
            {
                Grounding = []
            })
        ];
        yield return [Contract(Item("Connection", Provenance(Concepts[0])))];
        yield return
        [
            Contract(
                Item("Recall", Provenance(Concepts[0])),
                Item("Recall", Provenance(Concepts[0])))
        ];
    }

    private static RetrievalItemGenerationContract Contract(params GeneratedRetrievalItem[] items) =>
        new(RetrievalItemGenerationVersions.Current, items);

    private static GeneratedRetrievalItem Item(
        string type,
        params GeneratedRetrievalEvidence[] provenance)
    {
        var supportedText = string.Join(' ', provenance.Select(item => item.Evidence));
        return new GeneratedRetrievalItem(
            $"What does this explain: {supportedText}?",
            type,
            supportedText,
            $"Award credit for explaining {supportedText}.",
            provenance,
            Enum.GetValues<RetrievalItemGroundedField>()
                .SelectMany(field => provenance.Select(evidence =>
                    new GeneratedRetrievalFieldGrounding(field, evidence.ConceptId, evidence.Evidence)))
                .ToArray());
    }

    private static GeneratedRetrievalEvidence Provenance(ApprovedRetrievalConcept concept) =>
        new(concept.Id, concept.Evidence);
}
