using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeExtractionMetadataValidatorTests
{
    [Fact]
    public void ValidateAcceptsValidSuggestedMetadataAndNulls()
    {
        var validator = new KnowledgeExtractionMetadataValidator();
        var baseContract = CreateContract();

        validator.Validate(baseContract);
        validator.Validate(baseContract with
        {
            SuggestedSubject = "Computer Science",
            SuggestedTopic = "Neural Networks",
            SuggestedTags = ["ml", "backprop"]
        });
        validator.Validate(baseContract with
        {
            SuggestedTags = []
        });
    }

    [Theory]
    [MemberData(nameof(InvalidMetadataContracts))]
    public void ValidateRejectsInvalidSuggestedMetadata(KnowledgeExtractionContract contract)
    {
        var validator = new KnowledgeExtractionMetadataValidator();

        Assert.Throws<KnowledgeExtractionValidationException>(() => validator.Validate(contract));
    }

    [Fact]
    public void LearningSourceApplyInferredMetadataPopulatesOmittedFieldsWithoutOverwritingUserValues()
    {
        const string originalText = "Exact user notes.";
        var blankSource = new LearningSource("user-1", originalText);
        blankSource.ApplyInferredMetadata("  Biology ", " Cells ", ["biology", "Biology", " cells "]);

        Assert.Equal(originalText, blankSource.OriginalContent);
        Assert.Equal("Biology", blankSource.Subject);
        Assert.Equal("Cells", blankSource.Topic);
        Assert.NotNull(blankSource.Tags);
        Assert.Equal(["biology", "cells"], blankSource.Tags);

        var userTaggedSource = new LearningSource(
            "user-1",
            originalText,
            subject: "My Subject",
            topic: "My Topic",
            tags: ["user-tag"]);
        userTaggedSource.ApplyInferredMetadata("Inferred Subject", "Inferred Topic", ["inferred-tag"]);

        Assert.Equal(originalText, userTaggedSource.OriginalContent);
        Assert.Equal("My Subject", userTaggedSource.Subject);
        Assert.Equal("My Topic", userTaggedSource.Topic);
        Assert.NotNull(userTaggedSource.Tags);
        Assert.Equal(["user-tag"], userTaggedSource.Tags);
    }

    public static IEnumerable<object[]> InvalidMetadataContracts()
    {
        var baseContract = CreateContract();
        yield return [baseContract with { SuggestedSubject = "   " }];
        yield return [baseContract with { SuggestedSubject = new string('a', 201) }];
        yield return [baseContract with { SuggestedTopic = "   " }];
        yield return [baseContract with { SuggestedTopic = new string('b', 201) }];
        yield return [baseContract with { SuggestedTags = ["   "] }];
        yield return [baseContract with { SuggestedTags = [new string('c', 51)] }];
        yield return [baseContract with { SuggestedTags = ["Tag", "tag"] }];
        yield return [baseContract with { SuggestedTags = Enumerable.Range(1, 11).Select(i => $"tag-{i}").ToArray() }];
    }

    private static KnowledgeExtractionContract CreateContract() =>
        new(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Neural network",
                    "A model that learns patterns.",
                    null,
                    "Neural networks learn patterns.",
                    0.95,
                    [])
            ],
            []);
}
