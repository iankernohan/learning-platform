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

    public Guid? ProcessingAttemptId { get; private set; }

    public DateTimeOffset? ProcessingLeaseExpiresAt { get; private set; }

    public void StartProcessing(Guid attemptId, DateTimeOffset now, DateTimeOffset leaseExpiresAt)
    {
        if (attemptId == Guid.Empty)
        {
            throw new ArgumentException("A processing attempt ID is required.", nameof(attemptId));
        }

        ProcessingStatus = KnowledgeProcessingStatus.Processing;
        ProcessingAttemptCount++;
        LastProcessingAttemptAt = now;
        ProcessingAttemptId = attemptId;
        ProcessingLeaseExpiresAt = leaseExpiresAt;
        ProcessingErrorCode = null;
    }

    public void CompleteProcessing(Guid attemptId, DateTimeOffset now)
    {
        EnsureCurrentAttempt(attemptId);
        ProcessingStatus = KnowledgeProcessingStatus.Completed;
        LastProcessingAttemptAt = now;
        ProcessingAttemptId = null;
        ProcessingLeaseExpiresAt = null;
        ProcessingErrorCode = null;
    }

    public void FailProcessing(Guid attemptId, string errorCode, DateTimeOffset now)
    {
        EnsureCurrentAttempt(attemptId);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ProcessingStatus = KnowledgeProcessingStatus.Failed;
        LastProcessingAttemptAt = now;
        ProcessingAttemptId = null;
        ProcessingLeaseExpiresAt = null;
        ProcessingErrorCode = errorCode;
    }

    public void ApplyInferredMetadata(
        string? suggestedSubject,
        string? suggestedTopic,
        IReadOnlyList<string>? suggestedTags)
    {
        if (string.IsNullOrWhiteSpace(Subject) && !string.IsNullOrWhiteSpace(suggestedSubject))
        {
            Subject = suggestedSubject.Trim();
        }

        if (string.IsNullOrWhiteSpace(Topic) && !string.IsNullOrWhiteSpace(suggestedTopic))
        {
            Topic = suggestedTopic.Trim();
        }

        if ((Tags is null || Tags.Length == 0) && suggestedTags is { Count: > 0 })
        {
            var normalizedTags = suggestedTags
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Select(tag => tag.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (normalizedTags.Length > 0)
            {
                Tags = normalizedTags;
            }
        }
    }

    private void EnsureCurrentAttempt(Guid attemptId)
    {
        if (ProcessingAttemptId != attemptId)
        {
            throw new InvalidOperationException("The processing attempt is no longer current.");
        }
    }
}
