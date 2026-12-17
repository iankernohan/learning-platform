using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeExtractionNormalizerTests
{
    private readonly KnowledgeExtractionNormalizer _normalizer = new();
    private readonly KnowledgeExtractionValidator _validator = new();
    private readonly KnowledgeExtractionMetadataValidator _metadataValidator = new();

    [Fact]
    public void NormalizesBlankOptionalFieldsAndDeduplicatesFlagsAndTags()
    {
        const string source = "Neural networks learn patterns. Backpropagation adjusts weights.";
        var extraction = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Neural network",
                    "A model that learns patterns.",
                    "   ",
                    "Neural networks learn patterns.",
                    0.95,
                    [KnowledgeReviewFlag.Ambiguous, KnowledgeReviewFlag.Unsupported, KnowledgeReviewFlag.Ambiguous])
            ],
            [],
            SuggestedSubject: "",
            SuggestedTopic: "  \t\n ",
            SuggestedTags: ["  ml ", "", "ML", "   ", "backprop", "Backprop"]);

        var result = _normalizer.Normalize(extraction, source);
        Assert.NotNull(result.Extraction);
        _validator.Validate(result.Extraction, source);
        _metadataValidator.Validate(result.Extraction);

        Assert.Null(result.Extraction!.SuggestedSubject);
        Assert.Null(result.Extraction.SuggestedTopic);
        Assert.Equal(["ml", "backprop"], result.Extraction.SuggestedTags);
        Assert.Null(result.Extraction.Concepts[0].Explanation);
        Assert.Equal(
            [KnowledgeReviewFlag.Ambiguous, KnowledgeReviewFlag.Unsupported],
            result.Extraction.Concepts[0].ReviewFlags);
        Assert.False(result.UsedNormalizedEvidenceFallback(result.Extraction.Concepts[0]));
    }

    [Fact]
    public void DeduplicatesRelationshipsAndDropsSelfAndDanglingRelationships()
    {
        const string source = "Neural networks learn patterns. Backpropagation adjusts weights.";
        var extraction = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept("c1", "Neural network", "Learns patterns.", null, "Neural networks learn patterns.", 0.9, []),
                new ExtractedConcept("c2", "Backpropagation", "Adjusts weights.", null, "Backpropagation adjusts weights.", 0.9, [])
            ],
            [
                new ExtractedRelationship("c1", "c1", KnowledgeRelationshipType.Uses, "Neural networks learn patterns.", 0.9, []),
                new ExtractedRelationship("c1", "missing", KnowledgeRelationshipType.Uses, "Neural networks learn patterns.", 0.9, []),
                new ExtractedRelationship("missing", "c2", KnowledgeRelationshipType.DependsOn, "Backpropagation adjusts weights.", 0.9, []),
                new ExtractedRelationship(
                    "c1",
                    "c2",
                    KnowledgeRelationshipType.Uses,
                    "Backpropagation adjusts weights.",
                    0.85,
                    [KnowledgeReviewFlag.InsufficientSource, KnowledgeReviewFlag.InsufficientSource]),
                new ExtractedRelationship("c1", "c2", KnowledgeRelationshipType.Uses, "Backpropagation adjusts weights.", 0.70, [])
            ]);

        var result = _normalizer.Normalize(extraction, source);
        Assert.NotNull(result.Extraction);
        _validator.Validate(result.Extraction, source);

        var kept = Assert.Single(result.Extraction!.Relationships);
        Assert.Equal("c1", kept.FromConceptId);
        Assert.Equal("c2", kept.ToConceptId);
        Assert.Equal(KnowledgeRelationshipType.Uses, kept.Type);
        Assert.Equal(0.85, kept.Confidence);
        Assert.Equal([KnowledgeReviewFlag.InsufficientSource], kept.ReviewFlags);
        Assert.False(result.UsedNormalizedEvidenceFallback(kept));
    }

    [Fact]
    public void MatchesMultiPageMarkdownEvidenceAcrossHeadingsBulletsCalloutsLineBreaksAndPunctuation()
    {
        const string source =
            "## Memory Consolidation\r\n" +
            "- Long-term potentiation (LTP) strengthens\r\n" +
            "  - synaptic connections over time.\r\n" +
            "> Note: “Sleep” plays a key role — especially slow-wave sleep.\n\n" +
            "* Active recall reinforces retrieval paths.";

        var extraction = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Long-term potentiation",
                    "Strengthens synaptic connections over time.",
                    null,
                    "Long-term potentiation (LTP) strengthens synaptic connections over time.",
                    0.95,
                    []),
                new ExtractedConcept(
                    "c2",
                    "Sleep consolidation",
                    "Sleep plays a role in consolidation.",
                    null,
                    "Note: \"Sleep\" plays a key role - especially slow-wave sleep.",
                    0.92,
                    []),
                new ExtractedConcept(
                    "c3",
                    "Memory heading and recall",
                    "Consolidation and recall.",
                    null,
                    "Memory Consolidation Long-term potentiation (LTP) strengthens",
                    0.90,
                    []),
                new ExtractedConcept(
                    "c4",
                    "Active recall",
                    "Reinforces retrieval paths.",
                    null,
                    "Active recall reinforces retrieval paths.",
                    0.96,
                    [])
            ],
            [
                new ExtractedRelationship(
                    "c1",
                    "c2",
                    KnowledgeRelationshipType.PartOf,
                    "synaptic connections over time. Note: \"Sleep\" plays a key role - especially slow-wave sleep.",
                    0.88,
                    [])
            ]);

        var result = _normalizer.Normalize(extraction, source);
        Assert.NotNull(result.Extraction);
        _validator.Validate(result.Extraction, source);

        Assert.Equal(
            "Long-term potentiation (LTP) strengthens\r\n  - synaptic connections over time.",
            result.Extraction!.Concepts[0].Evidence);
        Assert.Equal(
            "Note: “Sleep” plays a key role — especially slow-wave sleep.",
            result.Extraction.Concepts[1].Evidence);
        Assert.Equal(
            "Memory Consolidation\r\n- Long-term potentiation (LTP) strengthens",
            result.Extraction.Concepts[2].Evidence);
        Assert.Equal(
            "Active recall reinforces retrieval paths.",
            result.Extraction.Concepts[3].Evidence);

        Assert.True(result.UsedNormalizedEvidenceFallback(result.Extraction.Concepts[0]));
        Assert.True(result.UsedNormalizedEvidenceFallback(result.Extraction.Concepts[1]));
        Assert.True(result.UsedNormalizedEvidenceFallback(result.Extraction.Concepts[2]));
        Assert.False(result.UsedNormalizedEvidenceFallback(result.Extraction.Concepts[3]));

        var rel = Assert.Single(result.Extraction.Relationships);
        Assert.Equal(
            "synaptic connections over time.\r\n> Note: “Sleep” plays a key role — especially slow-wave sleep.",
            rel.Evidence);
        Assert.True(result.UsedNormalizedEvidenceFallback(rel));

        Assert.All(result.Extraction.Concepts, c => Assert.Contains(c.Evidence, source, StringComparison.Ordinal));
        Assert.Contains(rel.Evidence, source, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsFabricatedEvidenceAndOverlongNormalizedSpan()
    {
        const string source = "## Section\n- Short sentence about neural networks.\n" +
            "  - Another detail about gradient descent.";
        var fabricated = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Neural network",
                    "Invented claim.",
                    null,
                    "Neural networks always outperform symbolic AI.",
                    0.95,
                    [])
            ],
            []);

        var fabricatedResult = _normalizer.Normalize(fabricated, source);
        var fabricatedException = Assert.Throws<KnowledgeExtractionValidationException>(
            () => _validator.Validate(fabricatedResult.Extraction, source));
        Assert.Equal(KnowledgeExtractionValidationReason.ConceptEvidenceNotFound, fabricatedException.Reason);

        var paddedSource = "Start " + new string(' ', 1_010) + "End";
        var overlongSpan = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Span",
                    "Overlong span.",
                    null,
                    "Start End",
                    0.95,
                    [])
            ],
            []);

        var overlongResult = _normalizer.Normalize(overlongSpan, paddedSource);
        var overlongException = Assert.Throws<KnowledgeExtractionValidationException>(
            () => _validator.Validate(overlongResult.Extraction, paddedSource));
        Assert.Equal(KnowledgeExtractionValidationReason.ConceptEvidenceNotFound, overlongException.Reason);
    }

    [Fact]
    public void SharedSourceEvidenceGrounderHandlesMarkdownBoundsAndRejectsParaphrases()
    {
        const string markdown =
            "### Heading\r\n" +
            "- First bullet with “smart quotes”\n" +
            "  * Nested bullet — with em-dash.\n";
        var grounder = new PersonalLearning.Application.Ai.SourceEvidenceGrounder();
        var prepared = grounder.Prepare(markdown);

        Assert.True(grounder.TryGround(
            "Heading First bullet with \"smart quotes\" Nested bullet - with em-dash.",
            prepared,
            out var grounded,
            out var usedFallback));
        Assert.True(usedFallback);
        Assert.Contains(grounded, markdown, StringComparison.Ordinal);
        Assert.True(grounded.Length <= PersonalLearning.Application.Ai.SourceEvidenceGrounder.MaxEvidenceLength);

        Assert.False(grounder.TryGround(
            "Heading First bullet with paraphrased text.",
            prepared,
            out _,
            out _));

        var longSource = new string('a', 1_001);
        var longPrepared = grounder.Prepare(longSource);
        Assert.False(grounder.TryGround(longSource, longPrepared, out _, out _));
    }
}
