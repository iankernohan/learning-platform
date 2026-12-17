using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.UnitTests;

public sealed class RetrievalItemGenerationValidatorTests
{
    private const string SourceText =
        "Neural networks learn patterns. Neural networks classify examples with learned patterns. Backpropagation adjusts weights.";

    private static readonly ApprovedRetrievalConcept[] Concepts =
    [
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Neural network", "A model that learns patterns.", null, "Neural networks learn patterns."),
        new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "Backpropagation", "An algorithm for adjusting weights.", null, "Backpropagation adjusts weights.")
    ];

    private static readonly ApprovedRetrievalConnection[] Connections =
    [
        new(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Concepts[0].Id,
            Concepts[1].Id,
            KnowledgeRelationshipType.Uses,
            "Backpropagation adjusts weights.")
    ];

    [Theory]
    [InlineData("Recall")]
    [InlineData("Explanation")]
    public void ValidateAcceptsSupportedSingleConceptExerciseTypes(string exerciseType)
    {
        new RetrievalItemGenerationValidator().Validate(
            Contract(new GeneratedRetrievalItem(exerciseType, [Concepts[0].Id])),
            SourceText,
            Concepts);
    }

    [Fact]
    public void ValidateRejectsApplicationWhenOnlySourceBackedExplanationIsAvailable()
    {
        var concept = Concepts[0] with
        {
            Explanation = "Neural networks learn patterns."
        };
        var contract = Contract(new GeneratedRetrievalItem("Application", [concept.Id]));

        var applicationException = Assert.Throws<RetrievalItemGenerationValidationException>(
            () => new RetrievalItemGenerationValidator().Validate(contract, SourceText, [concept]));
        Assert.Equal(RetrievalItemGenerationValidationReason.MissingApplicationEvidence, applicationException.Reason);

        Assert.Throws<ArgumentException>(() =>
            RetrievalItemGenerationValidator.CreatePrompt(RetrievalExerciseType.Application, [concept]));
        Assert.Throws<ArgumentException>(() =>
            RetrievalItemGenerationValidator.CreateReferenceAnswer(RetrievalExerciseType.Application, [concept]));
        Assert.Throws<ArgumentException>(() =>
            RetrievalItemGenerationValidator.CreateEvaluationRubric(RetrievalExerciseType.Application));
    }

    [Fact]
    public void ValidateAcceptsConnectionGroundedInAnApprovedRelationship()
    {
        var contract = Contract(new GeneratedRetrievalItem(
            "Connection",
            [Concepts[0].Id, Concepts[1].Id],
            Connections[0].Id));

        new RetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts, Connections);

        var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(RetrievalExerciseType.Connection);
        Assert.Contains("selected approved relationship", rubric, StringComparison.Ordinal);
        Assert.Contains("Do not award credit for denying the relationship", rubric, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateBuildsApplicationContentFromApprovedEvidence()
    {
        const string applicationEvidence = "Neural networks classify examples with learned patterns.";
        var concept = Concepts[0] with
        {
            ApplicationEvidence = applicationEvidence
        };
        var contract = Contract(new GeneratedRetrievalItem("Application", [concept.Id]));

        new RetrievalItemGenerationValidator().Validate(
            contract,
            $"{SourceText} {applicationEvidence}",
            [concept]);

        Assert.Equal(
            $"Apply {concept.Name} to this source-grounded example: \"{applicationEvidence}\".",
            RetrievalItemGenerationValidator.CreatePrompt(RetrievalExerciseType.Application, [concept]));
        Assert.Equal(
            $"{concept.Name}: {applicationEvidence}",
            RetrievalItemGenerationValidator.CreateReferenceAnswer(RetrievalExerciseType.Application, [concept]));
        var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(
            RetrievalExerciseType.Application,
            [concept]);
        Assert.Contains(applicationEvidence, rubric, StringComparison.Ordinal);
        Assert.Contains("unsupported details", rubric, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateRejectsConnectionWithoutMatchingApprovedRelationship()
    {
        var unrelatedConnection = Connections[0] with
        {
            ToConceptId = Guid.NewGuid()
        };
        var contract = Contract(new GeneratedRetrievalItem(
            "Connection",
            [Concepts[0].Id, Concepts[1].Id],
            Connections[0].Id));

        var connectionException = Assert.Throws<RetrievalItemGenerationValidationException>(
            () => new RetrievalItemGenerationValidator().Validate(
                contract,
                SourceText,
                Concepts,
                [unrelatedConnection]));
        Assert.Equal(RetrievalItemGenerationValidationReason.InvalidKnowledgeInput, connectionException.Reason);

        var missingRelationshipException = Assert.Throws<RetrievalItemGenerationValidationException>(
            () => new RetrievalItemGenerationValidator().Validate(
                Contract(new GeneratedRetrievalItem("Connection", [Concepts[0].Id, Concepts[1].Id], Guid.NewGuid())),
                SourceText,
                Concepts,
                Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.InvalidConnectionSelection, missingRelationshipException.Reason);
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
        var answer = RetrievalItemGenerationValidator.CreateReferenceAnswer(type, [Concepts[0]]);
        var rubric = RetrievalItemGenerationValidator.CreateEvaluationRubric(type);

        Assert.Equal("What is Neural network?", prompt);
        Assert.Contains(Concepts[0].Definition, answer, StringComparison.Ordinal);
        Assert.DoesNotContain(Concepts[0].Evidence, answer, StringComparison.Ordinal);
        Assert.DoesNotContain("not ", answer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not ", rubric, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnavailableGeneratorFailsClosed()
    {
        var generator = new UnavailableRetrievalItemGenerator();

        await Assert.ThrowsAsync<RetrievalItemGeneratorUnavailableException>(() =>
            generator.GenerateAsync(
                new RetrievalItemGenerationRequest(Guid.NewGuid(), SourceText, Concepts, Connections),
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
            Contract(new GeneratedRetrievalItem(
                "Connection",
                [Concepts[0].Id, Concepts[1].Id],
                Connections[0].Id)),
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
            Contract(new GeneratedRetrievalItem("Application", [Concepts[0].Id])),
            SourceText,
            new[] { Concepts[0] with { ApplicationEvidence = "not in source" } }
        ];
        yield return
        [
            Contract(new GeneratedRetrievalItem("Application", [Concepts[0].Id])),
            SourceText,
            new[] { Concepts[0] with
            {
                ApplicationEvidence = new string('x', KnowledgeConcept.MaxApplicationEvidenceLength + 1)
            } }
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
