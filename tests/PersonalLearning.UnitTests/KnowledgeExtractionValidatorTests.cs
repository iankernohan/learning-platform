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
    public void ValidateRejectsInvalidSchemaOrUnsupportedReferences(
        KnowledgeExtractionContract? extraction,
        KnowledgeExtractionValidationReason expectedReason)
    {
        var exception = Assert.Throws<KnowledgeExtractionValidationException>(
            () => new KnowledgeExtractionValidator().Validate(extraction, OriginalContent));

        Assert.Equal(expectedReason, exception.Reason);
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
    public void HighConfidenceConceptWithUnrelatedVerbatimEvidenceStillRequiresReview()
    {
        const string sourceText = "The sky appears blue because shorter wavelengths scatter more.";
        var concept = new KnowledgeConcept(
            "user-1",
            Guid.NewGuid(),
            "The sky is green",
            "The sky is green because plants reflect light.",
            null,
            "The sky appears blue",
            0.99,
            [],
            DateTimeOffset.UtcNow);

        new KnowledgeExtractionValidator().Validate(
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    new ExtractedConcept(
                        "sky",
                        concept.Name,
                        concept.Definition,
                        null,
                        concept.Evidence,
                        concept.Confidence,
                        [])
                ],
                []),
            sourceText);

        Assert.Equal(KnowledgeReviewStatus.NeedsReview, concept.ReviewStatus);
    }

    [Fact]
    public void HighConfidenceRelationshipWithoutFlagsStillRequiresReview()
    {
        var relationship = new KnowledgeRelationship(
            "user-1",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            KnowledgeRelationshipType.Uses,
            "Source evidence",
            1,
            [],
            DateTimeOffset.UtcNow);

        Assert.Equal(KnowledgeReviewStatus.NeedsReview, relationship.ReviewStatus);
    }

    [Fact]
    public void SourceProcessingCanFailAndRetryWithoutChangingOriginalText()
    {
        const string originalText = "Preserve these exact notes.";
        var source = new LearningSource("user-1", originalText);
        var now = DateTimeOffset.UtcNow;

        source.StartProcessing(Guid.NewGuid(), now, now.AddMinutes(5));
        source.FailProcessing(source.ProcessingAttemptId!.Value, "processor_unavailable", now);
        source.StartProcessing(Guid.NewGuid(), now.AddMinutes(1), now.AddMinutes(6));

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

    public static IEnumerable<object?[]> InvalidExtractions()
    {
        var valid = ValidExtraction();
        yield return [null, KnowledgeExtractionValidationReason.InvalidContractEnvelope];
        yield return [valid with { Version = "2.0" }, KnowledgeExtractionValidationReason.InvalidContractEnvelope];
        yield return [valid with { Concepts = [] }, KnowledgeExtractionValidationReason.InvalidContractEnvelope];
        yield return [valid with { Concepts = [null!, valid.Concepts[1]] }, KnowledgeExtractionValidationReason.InvalidContractEnvelope];
        yield return [valid with { Relationships = [null!] }, KnowledgeExtractionValidationReason.InvalidContractEnvelope];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { Id = "bad id!" },
                    valid.Concepts[1]
                ],
                Relationships = []
            },
            KnowledgeExtractionValidationReason.InvalidConceptId
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0],
                    valid.Concepts[1] with { Id = valid.Concepts[0].Id }
                ],
                Relationships = []
            },
            KnowledgeExtractionValidationReason.DuplicateConceptId
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { Explanation = "   " },
                    valid.Concepts[1]
                ]
            },
            KnowledgeExtractionValidationReason.InvalidConceptField
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { Evidence = "" },
                    valid.Concepts[1]
                ]
            },
            KnowledgeExtractionValidationReason.InvalidConceptField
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
            },
            KnowledgeExtractionValidationReason.ConceptEvidenceNotFound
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
            },
            KnowledgeExtractionValidationReason.InvalidConceptConfidence
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { Confidence = 1.1 },
                    valid.Concepts[1]
                ]
            },
            KnowledgeExtractionValidationReason.InvalidConceptConfidence
        ];
        yield return
        [
            valid with
            {
                Concepts =
                [
                    valid.Concepts[0] with { ReviewFlags = [KnowledgeReviewFlag.Ambiguous, KnowledgeReviewFlag.Ambiguous] },
                    valid.Concepts[1]
                ]
            },
            KnowledgeExtractionValidationReason.InvalidConceptReviewFlags
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { ToConceptId = "missing" }
                ]
            },
            KnowledgeExtractionValidationReason.InvalidRelationshipEndpoints
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { ToConceptId = valid.Relationships[0].FromConceptId }
                ]
            },
            KnowledgeExtractionValidationReason.SelfRelationship
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { Type = (KnowledgeRelationshipType)999 }
                ]
            },
            KnowledgeExtractionValidationReason.InvalidRelationshipType
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { Evidence = "not in source" }
                ]
            },
            KnowledgeExtractionValidationReason.RelationshipEvidenceNotFound
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { Confidence = -0.1 }
                ]
            },
            KnowledgeExtractionValidationReason.InvalidRelationshipConfidence
        ];
        yield return
        [
            valid with
            {
                Relationships =
                [
                    valid.Relationships[0] with { ReviewFlags = [(KnowledgeReviewFlag)999] }
                ]
            },
            KnowledgeExtractionValidationReason.InvalidRelationshipReviewFlags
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
            },
            KnowledgeExtractionValidationReason.DuplicateRelationship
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
