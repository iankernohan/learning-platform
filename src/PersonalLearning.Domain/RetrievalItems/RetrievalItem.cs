namespace PersonalLearning.Domain.RetrievalItems;

public sealed class RetrievalItem
{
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
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceAnswer);
        ArgumentException.ThrowIfNullOrWhiteSpace(evaluationRubric);
        ArgumentException.ThrowIfNullOrWhiteSpace(knowledgeFingerprint);
        ArgumentNullException.ThrowIfNull(conceptLinks);
        if (sourceId == Guid.Empty || !Enum.IsDefined(exerciseType) || generationOrdinal < 0 || conceptLinks.Count == 0)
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

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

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
        if (!Enum.IsDefined(exerciseType))
        {
            throw new ArgumentOutOfRangeException(nameof(exerciseType));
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
