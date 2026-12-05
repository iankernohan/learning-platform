namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeExtractionMetadataValidator
{
    public void Validate(KnowledgeExtractionContract? extraction)
    {
        if (extraction is null ||
            (extraction.SuggestedSubject is not null && !IsText(extraction.SuggestedSubject, 200)) ||
            (extraction.SuggestedTopic is not null && !IsText(extraction.SuggestedTopic, 200)) ||
            !IsSuggestedTagsValid(extraction.SuggestedTags))
        {
            throw new KnowledgeExtractionValidationException();
        }
    }

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static bool IsSuggestedTagsValid(IReadOnlyList<string>? tags)
    {
        if (tags is null)
        {
            return true;
        }

        if (tags.Count > 10)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            if (!IsText(tag, 50) || !seen.Add(tag.Trim()))
            {
                return false;
            }
        }

        return true;
    }
}
