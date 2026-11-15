namespace PersonalLearning.Domain.Knowledge;

public sealed class KnowledgeReviewEvent
{
    private KnowledgeReviewEvent()
    {
        UserId = null!;
        OldValue = null!;
        NewValue = null!;
    }

    public KnowledgeReviewEvent(
        string userId,
        Guid sourceId,
        Guid? conceptId,
        Guid? relationshipId,
        KnowledgeReviewAction action,
        string oldValue,
        string newValue,
        string? note,
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if ((conceptId is null) == (relationshipId is null))
        {
            throw new ArgumentException("A review event must reference exactly one knowledge item.");
        }

        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        ArgumentNullException.ThrowIfNull(oldValue);
        ArgumentNullException.ThrowIfNull(newValue);
        if (action == KnowledgeReviewAction.Clarify)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(note);
        }

        Id = Guid.NewGuid();
        UserId = userId;
        SourceId = sourceId;
        ConceptId = conceptId;
        RelationshipId = relationshipId;
        Action = action;
        OldValue = oldValue;
        NewValue = newValue;
        Note = note;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public Guid SourceId { get; private set; }

    public Guid? ConceptId { get; private set; }

    public Guid? RelationshipId { get; private set; }

    public KnowledgeReviewAction Action { get; private set; }

    public string OldValue { get; private set; }

    public string NewValue { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
