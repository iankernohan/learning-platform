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

    public KnowledgeProcessingStatus ProcessingStatus { get; private set; }

    public int ProcessingAttemptCount { get; private set; }

    public DateTimeOffset? LastProcessingAttemptAt { get; private set; }

    public string? ProcessingErrorCode { get; private set; }

    public void StartProcessing(DateTimeOffset now)
    {
        ProcessingStatus = KnowledgeProcessingStatus.Processing;
        ProcessingAttemptCount++;
        LastProcessingAttemptAt = now;
        ProcessingErrorCode = null;
    }

    public void CompleteProcessing(DateTimeOffset now)
    {
        ProcessingStatus = KnowledgeProcessingStatus.Completed;
        LastProcessingAttemptAt = now;
        ProcessingErrorCode = null;
    }

    public void FailProcessing(string errorCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ProcessingStatus = KnowledgeProcessingStatus.Failed;
        LastProcessingAttemptAt = now;
        ProcessingErrorCode = errorCode;
    }
}
