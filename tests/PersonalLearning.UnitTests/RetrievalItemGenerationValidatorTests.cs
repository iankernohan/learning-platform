using PersonalLearning.Application.RetrievalItems;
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
            Contract(new GeneratedRetrievalItem(exerciseType, [Concepts[0].Id])),
            SourceText,
            Concepts);
    }

    [Fact]
    public void ValidateAcceptsConnectionGroundedInMultipleApprovedConcepts()
    {
        var contract = Contract(new GeneratedRetrievalItem(
            "Connection",
            [Concepts[0].Id, Concepts[1].Id]));

        new RetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts);
    }

    [Theory]
    [MemberData(nameof(InvalidContracts))]
    public void ValidateRejectsInvalidContractOrUngroundedReferences(
        RetrievalItemGenerationContract contract,
        string sourceContent,
        IReadOnlyCollection<ApprovedRetrievalConcept> concepts)
    {
        Assert.Throws<RetrievalItemGenerationValidationException>(
            () => new RetrievalItemGenerationValidator().Validate(contract, sourceContent, concepts));
    }

    [Fact]
    public void GeneratedAnswerAndRubricAreDerivedOnlyFromApprovedKnowledge()
    {
        var type = RetrievalExerciseType.Recall;
        var prompt = RetrievalItemGenerationValidator.CreatePrompt(type, [Concepts[0]]);
        var answer = RetrievalItemGenerationValidator.CreateReferenceAnswer([Concepts[0]]);
        var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(type);

        Assert.Equal("What is Neural network?", prompt);
        Assert.Equal(Concepts[0].Evidence, answer);
        Assert.DoesNotContain("not ", answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not ", rubric, StringComparison.OrdinalIgnoreCase);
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
        var valid = Contract(new GeneratedRetrievalItem("Recall", [Concepts[0].Id]));
        var longEvidence = new string('x', 1_000);
        var tooLongAnswerConcepts = Enumerable.Range(0, 5)
            .Select(index => new ApprovedRetrievalConcept(
                Guid.NewGuid(),
                $"Concept {index}",
                "A definition.",
                null,
                longEvidence))
            .ToArray();
        var longSource = string.Join(' ', tooLongAnswerConcepts.Select(concept => concept.Evidence));

        yield return [valid with { Version = "2.0" }, SourceText, Concepts];
        yield return [Contract(new GeneratedRetrievalItem("Other", [Concepts[0].Id])), SourceText, Concepts];
        yield return [Contract(new GeneratedRetrievalItem("0", [Concepts[0].Id])), SourceText, Concepts];
        yield return [Contract(new GeneratedRetrievalItem("Recall", [Guid.NewGuid()])), SourceText, Concepts];
        yield return [Contract(new GeneratedRetrievalItem("Recall", [])), SourceText, Concepts];
        yield return
        [
            Contract(new GeneratedRetrievalItem("Recall", [Concepts[0].Id, Concepts[1].Id])),
            SourceText,
            Concepts
        ];
        yield return
        [
            Contract(new GeneratedRetrievalItem("Connection", [Concepts[0].Id])),
            SourceText,
            Concepts
        ];
        yield return
        [
            Contract(
                new GeneratedRetrievalItem("Recall", [Concepts[0].Id]),
                new GeneratedRetrievalItem("Recall", [Concepts[0].Id])),
            SourceText,
            Concepts
        ];
        yield return
        [
            valid,
            SourceText,
            new[] { Concepts[0], Concepts[0] }
        ];
        yield return
        [
            valid,
            "different source",
            Concepts
        ];
        yield return
        [
            Contract(new GeneratedRetrievalItem(
                "Connection",
                tooLongAnswerConcepts.Select(concept => concept.Id).ToArray())),
            longSource,
            tooLongAnswerConcepts
        ];
    }

    private static RetrievalItemGenerationContract Contract(params GeneratedRetrievalItem[] items) =>
        new(RetrievalItemGenerationVersions.Current, items);
}
