using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Domain.Knowledge;

public sealed class KnowledgeConcept
{
    private KnowledgeConcept()
    {
        UserId = null!;
        Name = null!;
        Definition = null!;
        Evidence = null!;
        ReviewFlags = [];
    }

    public KnowledgeConcept(
        string userId,
        Guid sourceId,
        string name,
        string definition,
        string? explanation,
        string evidence,
        double confidence,
        KnowledgeReviewFlag[] reviewFlags,
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(evidence);
        ArgumentNullException.ThrowIfNull(reviewFlags);
        if (confidence is < 0 or > 1 || !double.IsFinite(confidence))
        {
            throw new ArgumentOutOfRangeException(nameof(confidence));
        }

        Id = Guid.NewGuid();
        UserId = userId;
        SourceId = sourceId;
        Name = name;
        Definition = definition;
        Explanation = explanation;
        Evidence = evidence;
        Confidence = confidence;
        ReviewFlags = reviewFlags.Distinct().ToArray();
        ReviewStatus = ReviewFlags.Length == 0 && confidence >= 0.85
            ? KnowledgeReviewStatus.Accepted
            : KnowledgeReviewStatus.NeedsReview;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public Guid SourceId { get; private set; }

    public string Name { get; private set; }

    public string Definition { get; private set; }

    public string? Explanation { get; private set; }

    public string Evidence { get; private set; }

    public double Confidence { get; private set; }

    public KnowledgeReviewFlag[] ReviewFlags { get; private set; }

    public KnowledgeReviewStatus ReviewStatus { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Correct(string name, string definition, string? explanation, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition);
        Name = name;
        Definition = definition;
        Explanation = explanation;
        ReviewStatus = KnowledgeReviewStatus.NeedsReview;
        UpdatedAt = now;
    }

    public void SetReviewStatus(KnowledgeReviewStatus status, DateTimeOffset now)
    {
        ReviewStatus = status;
        UpdatedAt = now;
    }
}
