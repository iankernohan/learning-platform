using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeExtractionValidatorTests
{
    private const string OriginalContent = "Neural networks learn patterns. Backpropagation adjusts weights.";

    [Fact]
    public void ValidateAcceptsVersionedEvidenceBackedExtraction()
    {
        var extraction = ValidExtraction();

        new KnowledgeExtractionValidator().Validate(extraction, OriginalContent);
    }

    [Theory]
    [MemberData(nameof(InvalidExtractions))]
    public void ValidateRejectsInvalidSchemaOrUnsupportedReferences(KnowledgeExtractionContract extraction)
    {
        Assert.Throws<KnowledgeExtractionValidationException>(
            () => new KnowledgeExtractionValidator().Validate(extraction, OriginalContent));
    }

    [Fact]
    public void AmbiguousOrLowConfidenceExtractionRequiresReview()
    {
        var concept = ValidExtraction().Concepts[1];
        var entity = new KnowledgeConcept(
            "user-1",
            Guid.NewGuid(),
            concept.Name,
            concept.Definition,
            concept.Explanation,
            concept.Evidence,
            concept.Confidence,
            concept.ReviewFlags.ToArray(),
            DateTimeOffset.UtcNow);

        Assert.Equal(KnowledgeReviewStatus.NeedsReview, entity.ReviewStatus);
    }

    [Fact]
    public void SourceProcessingCanFailAndRetryWithoutChangingOriginalText()
    {
        const string originalText = "Preserve these exact notes.";
        var source = new LearningSource("user-1", originalText);
        var now = DateTimeOffset.UtcNow;

        source.StartProcessing(now);
        source.FailProcessing("processor_unavailable", now);
        source.StartProcessing(now.AddMinutes(1));

        Assert.Equal(originalText, source.OriginalContent);
        Assert.Equal(KnowledgeProcessingStatus.Processing, source.ProcessingStatus);
        Assert.Equal(2, source.ProcessingAttemptCount);
        Assert.Null(source.ProcessingErrorCode);
    }

    [Fact]
    public async Task UnapprovedProcessorFailsClosed()
    {
        var processor = new UnavailableKnowledgeProcessor();

        await Assert.ThrowsAsync<KnowledgeProcessorUnavailableException>(() =>
            processor.ExtractAsync(
                new KnowledgeExtractionRequest(Guid.NewGuid(), OriginalContent, null, null),
                CancellationToken.None));
    }

    public static IEnumerable<object[]> InvalidExtractions()
    {
        var valid = ValidExtraction();
        yield return [valid with { Version = "2.0" }];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { ToConceptId = "missing" }
                ]
            }
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { Evidence = "not in source" },
                    valid.Concepts[1]
                ]
            }
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { Confidence = double.NaN },
                    valid.Concepts[1]
                ]
            }
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0],
                    valid.Relationships[0]
                ]
            }
        ];
    }

    private static KnowledgeExtractionContract ValidExtraction() =>
        new(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "network",
                    "Neural network",
                    "A model that learns patterns.",
                    null,
                    "Neural networks learn patterns.",
                    0.96,
                    []),
                new ExtractedConcept(
                    "backprop",
                    "Backpropagation",
                    "An algorithm for adjusting model weights.",
                    null,
                    "Backpropagation",
                    0.4,
                    [KnowledgeReviewFlag.Ambiguous])
            ],
            [
                new ExtractedRelationship(
                    "network",
                    "backprop",
                    KnowledgeRelationshipType.Uses,
                    "Backpropagation adjusts weights.",
                    0.8,
                    [])
            ]);
}
