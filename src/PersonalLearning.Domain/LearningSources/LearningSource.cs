namespace PersonalLearning.Domain.LearningSources;

public sealed class LearningSource
{
    private LearningSource()
    {
        UserId = null!;
        OriginalContent = null!;
    }

    public LearningSource(
        string userId,
        string originalContent,
        string? subject = null,
        string? topic = null,
        string? source = null,
        string[]? tags = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(originalContent);

        Id = Guid.NewGuid();
        UserId = userId;
        OriginalContent = originalContent;
        Subject = subject;
        Topic = topic;
        Source = source;
        Tags = tags?.ToArray();
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public string OriginalContent { get; private set; }

    public string? Subject { get; private set; }

    public string? Topic { get; private set; }

    public string? Source { get; private set; }

    public string[]? Tags { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
