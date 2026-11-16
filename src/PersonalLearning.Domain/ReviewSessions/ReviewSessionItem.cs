using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewSessionItem
{
    private ReviewSessionItem()
    {
        UserId = null!;
        Prompt = null!;
    }

    public ReviewSessionItem(
        Guid sessionId,
        string userId,
        Guid retrievalItemId,
        int order,
        string prompt,
        RetrievalExerciseType exerciseType,
        bool isNew)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        if (sessionId == Guid.Empty ||
            retrievalItemId == Guid.Empty ||
            order < 0 ||
            !Enum.IsDefined(exerciseType))
        {
            throw new ArgumentException("The review session item is invalid.");
        }

        Id = Guid.NewGuid();
        SessionId = sessionId;
        UserId = userId;
        RetrievalItemId = retrievalItemId;
        Order = order;
        Prompt = prompt;
        ExerciseType = exerciseType;
        IsNew = isNew;
    }

    public Guid Id { get; private set; }

    public Guid SessionId { get; private set; }

    public string UserId { get; private set; }

    public Guid RetrievalItemId { get; private set; }

    public int Order { get; private set; }

    public string Prompt { get; private set; }

    public RetrievalExerciseType ExerciseType { get; private set; }

    public bool IsNew { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }
}
