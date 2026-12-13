using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class ImageTextMarkdownScorerTests
{
    [Fact]
    public void ExactAndNormalizedMatchProducesPerfectStructuralAndTextScores()
    {
        const string reference = "# Biology Notes\n\n## Cell Cycle\n\n- Interphase\n  - G1 phase\n1. Mitosis\n2. Cytokinesis\n\n> Remember checkpoints";
        const string actual = "# Biology Notes\r\n\r\n## Cell Cycle\r\n\r\n• Interphase\r\n\t- G1 phase\r\n1. Mitosis\r\n2. Cytokinesis\r\n\r\n> Remember checkpoints";

        var score = ImageTextMarkdownScorer.Score(actual, reference);

        Assert.True(score.HasReference);
        Assert.True(score.HeadingCountMatch);
        Assert.True(score.HeadingLevelsMatch);
        Assert.True(score.ListStructureMatch);
        Assert.Equal(1.0, score.TokenOverlapF1!.Value, precision: 6);
        Assert.Equal(0.0, score.CharacterErrorRate!.Value, precision: 6);
        Assert.Equal(1.0, score.NormalizedCharSimilarity!.Value, precision: 6);
        Assert.Equal(2, score.ActualStructure.HeadingCount);
        Assert.Equal([1, 2], score.ActualStructure.HeadingLevels);
        Assert.Equal(2, score.ActualStructure.BulletItemCount);
        Assert.Equal(2, score.ActualStructure.NumberedItemCount);
        Assert.Equal(1, score.ActualStructure.MaxIndentLevel);
        Assert.Equal(1, score.ActualStructure.CalloutLineCount);
        Assert.Equal(0, score.ActualStructure.IllegibleMarkerCount);
    }

    [Fact]
    public void DetectsHeadingLevelAndNestedIndentationMismatchesAndCountsIllegible()
    {
        const string reference = "# Topic\n\n## Subtopic\n\n- Parent\n  - Child\n- [illegible] term";
        const string actual = "# Topic\n\n### Subtopic\n\n- Parent\n- Child\n- [illegible] term";

        var score = ImageTextMarkdownScorer.Score(actual, reference);

        Assert.True(score.HasReference);
        Assert.True(score.HeadingCountMatch);
        Assert.False(score.HeadingLevelsMatch);
        Assert.False(score.ListStructureMatch);
        Assert.Equal(1, score.ActualStructure.IllegibleMarkerCount);
        Assert.Equal(1.0, score.TokenOverlapF1!.Value, precision: 6);
        Assert.InRange(score.NormalizedCharSimilarity!.Value, 0.7, 0.99);
    }

    [Fact]
    public void WithoutReferenceReturnsActualStructureAndNullComparisonMetrics()
    {
        const string actual = "# Lecture\n\n1. First [illegible]\n2. Second";

        var score = ImageTextMarkdownScorer.Score(actual, referenceMarkdown: null);

        Assert.False(score.HasReference);
        Assert.Null(score.ReferenceStructure);
        Assert.Null(score.HeadingCountMatch);
        Assert.Null(score.HeadingLevelsMatch);
        Assert.Null(score.ListStructureMatch);
        Assert.Null(score.TokenOverlapF1);
        Assert.Null(score.CharacterErrorRate);
        Assert.Null(score.NormalizedCharSimilarity);
        Assert.Equal(1, score.ActualStructure.HeadingCount);
        Assert.Equal(2, score.ActualStructure.NumberedItemCount);
        Assert.Equal(1, score.ActualStructure.IllegibleMarkerCount);
    }
}
