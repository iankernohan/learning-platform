using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeAutoAcceptancePolicyTests
{
    private const string OriginalContent = "The source states: A model learns patterns.";
    private readonly KnowledgeAutoAcceptancePolicy _policy = new();

    [Fact]
    public void AcceptsHighConfidenceConceptWithDefinitionInSourceEvidenceAndNoFlags()
    {
        var concept = CreateConcept(
            "A model learns patterns.",
            "The source states: A model learns patterns.",
            0.85,
            []);

        Assert.True(_policy.IsEligible(concept, OriginalContent));
    }

    [Theory]
    [InlineData(0.849)]
    [InlineData(0.0)]
    public void RejectsConfidenceBelowThreshold(double confidence)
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
    [InlineData("A model helps.", "The source states: A model learns patterns.")]
    [InlineData("A model learns.", "The source states: A model learns patterns.")]
    public void RejectsEvidenceThatDoesNotContainTheCompleteDefinition(string definition, string evidence)
    {
        Assert.False(_policy.IsEligible(CreateConcept(definition, evidence, 0.99, []), OriginalContent));
    }

    [Fact]
    public void RejectsEvidenceThatIsNotAnExactSourceSubstring()
    {
        Assert.False(_policy.IsEligible(
            CreateConcept("A model learns patterns.", "A model learns patterns.", 0.99, []),
            "A model learns pattern."));
    }

    private static ExtractedConcept CreateConcept(
        string definition,
        string evidence,
        double confidence,
        KnowledgeReviewFlag[] reviewFlags) =>
        new("model", "Model", definition, null, evidence, confidence, reviewFlags);
}
