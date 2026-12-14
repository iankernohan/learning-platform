using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeAutoAcceptancePolicyTests
{
    private const string OriginalContent = "The source states: A model learns patterns.";
    private readonly KnowledgeAutoAcceptancePolicy _policy = new();

    [Theory]
    [InlineData(0.80)]
    [InlineData(0.85)]
    [InlineData(0.95)]
    public void AcceptsHighConfidenceConceptWithSynthesizedDefinitionAndVerbatimSourceEvidenceAndNoFlags(double confidence)
    {
        var concept = CreateConcept(
            "A computational model that learns patterns from training data.",
            "The source states: A model learns patterns.",
            confidence,
            []);

        Assert.True(_policy.IsEligible(concept, OriginalContent));
    }

    [Theory]
    [InlineData(0.799)]
    [InlineData(0.0)]
    public void RejectsConceptConfidenceBelowThreshold(double confidence)
    {
        Assert.False(_policy.IsEligible(
            CreateConcept("A model learns patterns.", "The source states: A model learns patterns.", confidence, []),
            OriginalContent));
    }

    [Fact]
    public void RejectsConceptWithAnyReviewFlag()
    {
        Assert.False(_policy.IsEligible(
            CreateConcept(
                "A model learns patterns.",
                "The source states: A model learns patterns.",
                0.99,
                [KnowledgeReviewFlag.Ambiguous]),
            OriginalContent));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A model learns pattern.")]
    public void RejectsConceptEvidenceThatIsBlankOrNotAnExactSourceSubstring(string evidence)
    {
        Assert.False(_policy.IsEligible(
            CreateConcept("A model learns patterns.", evidence, 0.99, []),
            OriginalContent));
    }

    [Theory]
    [InlineData(0.80)]
    [InlineData(0.92)]
    public void AcceptsHighConfidenceRelationshipWithVerbatimSourceEvidenceAndNoFlags(double confidence)
    {
        var relationship = CreateRelationship(
            "The source states: A model learns patterns.",
            confidence,
            []);

        Assert.True(_policy.IsEligible(relationship, OriginalContent));
    }

    [Theory]
    [InlineData(0.799)]
    [InlineData(0.0)]
    public void RejectsRelationshipConfidenceBelowThreshold(double confidence)
    {
        Assert.False(_policy.IsEligible(
            CreateRelationship("The source states: A model learns patterns.", confidence, []),
            OriginalContent));
    }

    [Fact]
    public void RejectsRelationshipWithAnyReviewFlag()
    {
        Assert.False(_policy.IsEligible(
            CreateRelationship(
                "The source states: A model learns patterns.",
                0.99,
                [KnowledgeReviewFlag.Ambiguous]),
            OriginalContent));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A model learns pattern.")]
    public void RejectsRelationshipEvidenceThatIsBlankOrNotAnExactSourceSubstring(string evidence)
    {
        Assert.False(_policy.IsEligible(
            CreateRelationship(evidence, 0.99, []),
            OriginalContent));
    }

    [Fact]
    public void RejectsConceptAndRelationshipWhenEvidenceRequiredNormalizedFallback()
    {
        var concept = CreateConcept(
            "A computational model that learns patterns.",
            "The source states: A model learns patterns.",
            0.99,
            []);
        var relationship = CreateRelationship(
            "The source states: A model learns patterns.",
            0.99,
            []);

        Assert.True(_policy.IsEligible(concept, OriginalContent, usedNormalizedEvidenceFallback: false));
        Assert.False(_policy.IsEligible(concept, OriginalContent, usedNormalizedEvidenceFallback: true));

        Assert.True(_policy.IsEligible(relationship, OriginalContent, usedNormalizedEvidenceFallback: false));
        Assert.False(_policy.IsEligible(relationship, OriginalContent, usedNormalizedEvidenceFallback: true));
    }

    private static ExtractedConcept CreateConcept(
        string definition,
        string evidence,
        double confidence,
        KnowledgeReviewFlag[] reviewFlags) =>
        new("model", "Model", definition, null, evidence, confidence, reviewFlags);

    private static ExtractedRelationship CreateRelationship(
        string evidence,
        double confidence,
        KnowledgeReviewFlag[] reviewFlags) =>
        new("model", "patterns", KnowledgeRelationshipType.Uses, evidence, confidence, reviewFlags);
}
