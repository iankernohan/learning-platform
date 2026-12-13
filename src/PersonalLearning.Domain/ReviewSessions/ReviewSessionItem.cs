using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewSessionItem
{
    public const int MaximumAnswerLength = 10_000;
    public const int MaxFollowUpTurns = 2;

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

    public string? Answer { get; private set; }

    public string? FollowUpAnswer { get; private set; }

    public string? FollowUpTurnsJson { get; private set; }

    public string? EvaluationJson { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public void SetEvaluation(
        string answer,
        string? followUpAnswer,
        string evaluationJson,
        string? followUpTurnsJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(answer);
        ArgumentException.ThrowIfNullOrWhiteSpace(evaluationJson);
        if (answer.Length > MaximumAnswerLength ||
            followUpAnswer?.Length > MaximumAnswerLength ||
            CompletedAt is not null)
        {
            throw new ArgumentException("The review answer is invalid.");
        }

        Answer = answer;
        FollowUpAnswer = followUpAnswer;
        FollowUpTurnsJson = followUpTurnsJson;
        EvaluationJson = evaluationJson;
    }

    public void Complete(DateTimeOffset completedAt)
    {
        if (CompletedAt is not null || string.IsNullOrWhiteSpace(Answer) ||
            string.IsNullOrWhiteSpace(EvaluationJson))
        {
            throw new InvalidOperationException("The review item has no evaluation to confirm.");
        }

        CompletedAt = completedAt.ToUniversalTime();
    }

    public void UpdateOrder(int order)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(order);
        Order = order;
    }
}
