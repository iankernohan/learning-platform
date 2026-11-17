namespace PersonalLearning.Domain.RetrievalItems;

public sealed class RetrievalItem
{
    public const int MaximumPromptLength = 2_000;
    public const int MaximumReferenceAnswerLength = 4_000;
    public const int MaximumEvaluationRubricLength = 4_000;

    private RetrievalItem()
    {
        UserId = null!;
        Prompt = null!;
        ReferenceAnswer = null!;
        EvaluationRubric = null!;
        KnowledgeFingerprint = null!;
        ConceptLinks = [];
    }

    public RetrievalItem(
        string userId,
        Guid sourceId,
        string prompt,
        RetrievalExerciseType exerciseType,
        string referenceAnswer,
        string evaluationRubric,
        string knowledgeFingerprint,
        int generationOrdinal,
        IReadOnlyCollection<RetrievalItemConcept> conceptLinks,
        DateTimeOffset createdAt,
        Guid? relationshipId = null,
        string? relationshipEvidence = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceAnswer);
        ArgumentException.ThrowIfNullOrWhiteSpace(evaluationRubric);
        ArgumentException.ThrowIfNullOrWhiteSpace(knowledgeFingerprint);
        ArgumentNullException.ThrowIfNull(conceptLinks);
        if (sourceId == Guid.Empty ||
            !Enum.IsDefined(exerciseType) ||
            generationOrdinal < 0 ||
            conceptLinks.Count == 0 ||
            (exerciseType == RetrievalExerciseType.Connection) != (relationshipId is not null) ||
            (relationshipId is not null &&
             (relationshipId == Guid.Empty ||
              string.IsNullOrWhiteSpace(relationshipEvidence) ||
              relationshipEvidence.Length > 1_000)) ||
            (relationshipId is null && relationshipEvidence is not null))
        {
            throw new ArgumentException("The retrieval item references are invalid.");
        }

        Id = Guid.NewGuid();
        UserId = userId;
        SourceId = sourceId;
        Prompt = prompt;
        ExerciseType = exerciseType;
        ReferenceAnswer = referenceAnswer;
        EvaluationRubric = evaluationRubric;
        KnowledgeFingerprint = knowledgeFingerprint;
        GenerationOrdinal = generationOrdinal;
        ConceptLinks = conceptLinks.ToList();
        RelationshipId = relationshipId;
        RelationshipEvidence = relationshipEvidence;
        IsActive = true;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public Guid SourceId { get; private set; }

    public string Prompt { get; private set; }

    public RetrievalExerciseType ExerciseType { get; private set; }

    public string ReferenceAnswer { get; private set; }

    public string EvaluationRubric { get; private set; }

    public bool IsActive { get; private set; }

    public string KnowledgeFingerprint { get; private set; }

    public int GenerationOrdinal { get; private set; }

    public ICollection<RetrievalItemConcept> ConceptLinks { get; private set; }

    public Guid? RelationshipId { get; private set; }

    public string? RelationshipEvidence { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool SupportsExerciseType(RetrievalExerciseType exerciseType) =>
        Enum.IsDefined(exerciseType) &&
        (exerciseType == RetrievalExerciseType.Connection) == (RelationshipId is not null);

    public void Update(
        string prompt,
        RetrievalExerciseType exerciseType,
        string referenceAnswer,
        string evaluationRubric,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceAnswer);
        ArgumentException.ThrowIfNullOrWhiteSpace(evaluationRubric);
        if (!SupportsExerciseType(exerciseType))
        {
            throw new ArgumentException(
                "The exercise type must match the item's relationship provenance.",
                nameof(exerciseType));
        }
        if (prompt.Length > MaximumPromptLength)
        {
            throw new ArgumentOutOfRangeException(nameof(prompt));
        }
        if (referenceAnswer.Length > MaximumReferenceAnswerLength)
        {
            throw new ArgumentOutOfRangeException(nameof(referenceAnswer));
        }
        if (evaluationRubric.Length > MaximumEvaluationRubricLength)
        {
            throw new ArgumentOutOfRangeException(nameof(evaluationRubric));
        }

        Prompt = prompt;
        ExerciseType = exerciseType;
        ReferenceAnswer = referenceAnswer;
        EvaluationRubric = evaluationRubric;
        UpdatedAt = now;
    }

    public void SetActive(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        UpdatedAt = now;
    }
}
