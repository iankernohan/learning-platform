using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewLog
{
    private ReviewLog()
    {
        UserId = null!;
        Prompt = null!;
        Answer = null!;
        EvaluationJson = null!;
        SuggestedRating = null!;
        ConfirmedRating = null!;
        SchedulingStateJson = null!;
    }

    public ReviewLog(
        string userId,
        Guid reviewSessionItemId,
        Guid retrievalItemId,
        DateTimeOffset reviewedAt,
        string prompt,
        RetrievalExerciseType exerciseType,
        string answer,
        string? followUpAnswer,
        string evaluationJson,
        string suggestedRating,
        string confirmedRating,
        string schedulingStateJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(answer);
        ArgumentException.ThrowIfNullOrWhiteSpace(evaluationJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedRating);
        ArgumentException.ThrowIfNullOrWhiteSpace(confirmedRating);
        ArgumentException.ThrowIfNullOrWhiteSpace(schedulingStateJson);
        if (reviewSessionItemId == Guid.Empty ||
            retrievalItemId == Guid.Empty ||
            !Enum.IsDefined(exerciseType) ||
            answer.Length > ReviewSessionItem.MaximumAnswerLength ||
            followUpAnswer?.Length > ReviewSessionItem.MaximumAnswerLength)
        {
            throw new ArgumentException("The review log is invalid.");
        }

        Id = Guid.NewGuid();
        UserId = userId;
        ReviewSessionItemId = reviewSessionItemId;
        RetrievalItemId = retrievalItemId;
        ReviewedAt = reviewedAt.ToUniversalTime();
        Prompt = prompt;
        ExerciseType = exerciseType;
        Answer = answer;
        FollowUpAnswer = followUpAnswer;
        EvaluationJson = evaluationJson;
        SuggestedRating = suggestedRating;
        ConfirmedRating = confirmedRating;
        SchedulingStateJson = schedulingStateJson;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public Guid ReviewSessionItemId { get; private set; }

    public Guid RetrievalItemId { get; private set; }

    public DateTimeOffset ReviewedAt { get; private set; }

    public string Prompt { get; private set; }

    public RetrievalExerciseType ExerciseType { get; private set; }

    public string Answer { get; private set; }

    public string? FollowUpAnswer { get; private set; }

    public string EvaluationJson { get; private set; }

    public string SuggestedRating { get; private set; }

    public string ConfirmedRating { get; private set; }

    public string SchedulingStateJson { get; private set; }
}
