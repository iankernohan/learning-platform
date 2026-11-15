using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.UnitTests;

public sealed class LearningSourceTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  \r\n\t")]
    public void ConstructorRejectsEmptyOriginalContent(string originalContent)
    {
        Assert.Throws<ArgumentException>(() => new LearningSource("user-123", originalContent));
    }

    [Fact]
    public void ConstructorPreservesOriginalContentAndOptionalMetadata()
    {
        const string originalContent = "  Notes\r\nwith\ttabs and unicode: café 🧠  ";
        var tags = new[] { "biology", "exam" };

        var source = new LearningSource(
            "user-123",
            originalContent,
            "Biology",
            "Cells",
            "Lecture notes",
            tags);

        tags[0] = "changed";

        Assert.Equal(originalContent, source.OriginalContent);
        Assert.Equal("user-123", source.UserId);
        Assert.Equal("Biology", source.Subject);
        Assert.Equal("Cells", source.Topic);
        Assert.Equal("Lecture notes", source.Source);
        Assert.Equal(["biology", "exam"], Assert.IsType<string[]>(source.Tags));
    }

    [Fact]
    public void ConstructorAllowsOmittedMetadata()
    {
        var source = new LearningSource("user-123", "Original learning material");

        Assert.Null(source.Subject);
        Assert.Null(source.Topic);
        Assert.Null(source.Source);
        Assert.Null(source.Tags);
    }
}
