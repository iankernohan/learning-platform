using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.UnitTests;

public sealed class PedagogicalRetrievalItemGenerationValidatorTests
{
    private const string SourceText =
        "Neural networks learn patterns from training examples. Backpropagation adjusts weights using gradient descent.";

    private static readonly ApprovedRetrievalConcept[] Concepts =
    [
        new(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "Neural network",
            "A model that learns patterns.",
            "It generalizes across examples.",
            "Neural networks learn patterns from training examples."),
        new(
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Backpropagation",
            "An algorithm for adjusting weights.",
            null,
            "Backpropagation adjusts weights using gradient descent.")
    ];

    private static readonly ApprovedRetrievalConnection[] Connections =
    [
        new(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Concepts[0].Id,
            Concepts[1].Id,
            KnowledgeRelationshipType.Uses,
            "Backpropagation adjusts weights using gradient descent.")
    ];

    [Theory]
    [InlineData("Recall")]
    [InlineData("Explanation")]
    [InlineData("Application")]
    public void AcceptsAuthoredSingleConceptExercisesWithVerbatimEvidenceWithoutApplicationEvidence(string exerciseType)
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    exerciseType,
                    [Concepts[0].Id],
                    null,
                    $"How would you use {Concepts[0].Name} to classify new inputs?",
                    "A neural network learns patterns from training examples to classify new inputs.",
                    "Award credit for explaining pattern learning from training examples.",
                    ["Neural networks learn patterns from training examples."])
            ]);

        new PedagogicalRetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts, Connections);
    }

    [Fact]
    public void AcceptsAuthoredConnectionExerciseWithVerbatimEvidence()
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Connection",
                    [Concepts[0].Id, Concepts[1].Id],
                    Connections[0].Id,
                    "How do neural networks and backpropagation work together during training?",
                    "Neural networks use backpropagation to adjust weights using gradient descent.",
                    "Award credit for connecting pattern learning with weight adjustment via gradient descent.",
                    [
                        "Neural networks learn patterns from training examples.",
                        "Backpropagation adjusts weights using gradient descent."
                    ])
            ]);

        new PedagogicalRetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts, Connections);
    }

    [Fact]
    public void RejectsAuthoredItemWithNonVerbatimEvidence()
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Application",
                    [Concepts[0].Id],
                    null,
                    "Apply neural networks to a new dataset.",
                    "They learn patterns.",
                    "Award credit for pattern learning.",
                    ["This quote does not appear in the original source."])
            ]);

        var exception = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            new PedagogicalRetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts, Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.ItemEvidenceNotFound, exception.Reason);
    }

    [Fact]
    public void RejectsAuthoredItemWhenPromptOrRubricIsMissing()
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[0].Id],
                    null,
                    "What is a neural network?",
                    "A model that learns patterns.",
                    null,
                    ["Neural networks learn patterns from training examples."])
            ]);

        var exception = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            new PedagogicalRetrievalItemGenerationValidator().Validate(contract, SourceText, Concepts, Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.InvalidAuthoredContent, exception.Reason);
    }

    [Fact]
    public void ReportsSpecificReasonsForDuplicateConnectionAndKnowledgeValidationFailures()
    {
        var validator = new PedagogicalRetrievalItemGenerationValidator();

        var duplicateException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            validator.Validate(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [
                        new GeneratedRetrievalItem("Recall", [Concepts[0].Id]),
                        new GeneratedRetrievalItem("Recall", [Concepts[0].Id])
                    ]),
                SourceText,
                Concepts,
                Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.DuplicateItemKey, duplicateException.Reason);

        var connectionException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            validator.Validate(
                new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [
                        new GeneratedRetrievalItem("Connection", [Concepts[0].Id, Concepts[1].Id], null)
                    ]),
                SourceText,
                Concepts,
                Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.InvalidConnectionSelection, connectionException.Reason);

        var conceptEvidenceException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            validator.ValidateKnowledge(
                SourceText,
                [Concepts[0] with { Evidence = "Not present in source text." }],
                Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.ConceptEvidenceNotFound, conceptEvidenceException.Reason);

        var connectionEvidenceException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            validator.ValidateKnowledge(
                SourceText,
                Concepts,
                [Connections[0] with { Evidence = "Not present in source text." }]));
        Assert.Equal(RetrievalItemGenerationValidationReason.ConnectionEvidenceNotFound, connectionEvidenceException.Reason);
    }
}
