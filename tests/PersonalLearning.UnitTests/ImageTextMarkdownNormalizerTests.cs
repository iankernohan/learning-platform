using PersonalLearning.Application.ImageTextExtraction;

namespace PersonalLearning.UnitTests;

public sealed class ImageTextMarkdownNormalizerTests
{
    private readonly ImageTextMarkdownNormalizer _normalizer = new();

    [Fact]
    public void NormalizesLineEndingsAndCollapsesExcessiveBlankLines()
    {
        const string input = "# Biology Notes\r\n\r\n\r\n\r\nParagraph one.\r\r\rParagraph two.\r\n\r\n\r\n";

        var result = _normalizer.Normalize(input);

        Assert.Equal("# Biology Notes\n\nParagraph one.\n\nParagraph two.", result);
    }

    [Fact]
    public void ConvertsLeadingTabsToTwoSpaceIndentationAndPreservesHierarchy()
    {
        const string input = "- Top item\n\t- Child item\n\t\t- Grandchild item";

        var result = _normalizer.Normalize(input);

        Assert.Equal("- Top item\n  - Child item\n    - Grandchild item", result);
    }

    [Fact]
    public void NormalizesBulletGlyphsWhilePreservingHeadingsNumberedListsCalloutsAndIllegibleMarkers()
    {
        const string input =
            "## Key Concepts   \n" +
            "• First bullet\n" +
            "\t◦ Nested circle bullet\n" +
            "\t\t▪ Deep square bullet\n" +
            "* Asterisk bullet\n" +
            "– En-dash bullet\n" +
            "1. Numbered step with *emphasis* and [illegible]\n" +
            "> Callout: remember [illegible] details  ";

        var expected =
            "## Key Concepts\n" +
            "- First bullet\n" +
            "  - Nested circle bullet\n" +
            "    - Deep square bullet\n" +
            "- Asterisk bullet\n" +
            "- En-dash bullet\n" +
            "1. Numbered step with *emphasis* and [illegible]\n" +
            "> Callout: remember [illegible] details";

        var result = _normalizer.Normalize(input);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void ReturnsEmptyStringForNullOrWhitespaceInput()
    {
        Assert.Equal(string.Empty, _normalizer.Normalize(null));
        Assert.Equal(string.Empty, _normalizer.Normalize("   \r\n\t  "));
    }
}
