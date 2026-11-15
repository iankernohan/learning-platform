using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Domain.Knowledge;

public sealed class KnowledgeRelationship
{
    private KnowledgeRelationship()
    {
        UserId = null!;
        Evidence = null!;
        ReviewFlags = [];
    }

    public KnowledgeRelationship(
        string userId,
        Guid sourceId,
        Guid fromConceptId,
        Guid toConceptId,
        KnowledgeRelationshipType type,
        string evidence,
        double confidence,
        KnowledgeReviewFlag[] reviewFlags,
        DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (fromConceptId == toConceptId)
        {
            throw new ArgumentException("A relationship must connect two different concepts.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(evidence);
        ArgumentNullException.ThrowIfNull(reviewFlags);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        if (confidence is < 0 or > 1 || !double.IsFinite(confidence))
        {
            throw new ArgumentOutOfRangeException(nameof(confidence));
        }

        Id = Guid.NewGuid();
        UserId = userId;
        SourceId = sourceId;
        FromConceptId = fromConceptId;
        ToConceptId = toConceptId;
        Type = type;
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

    public Guid FromConceptId { get; private set; }

    public Guid ToConceptId { get; private set; }

    public KnowledgeRelationshipType Type { get; private set; }

    public string Evidence { get; private set; }

    public double Confidence { get; private set; }

    public KnowledgeReviewFlag[] ReviewFlags { get; private set; }

    public KnowledgeReviewStatus ReviewStatus { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Correct(KnowledgeRelationshipType type, DateTimeOffset now)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        Type = type;
        ReviewStatus = KnowledgeReviewStatus.NeedsReview;
        UpdatedAt = now;
    }

    public void SetReviewStatus(KnowledgeReviewStatus status, DateTimeOffset now)
    {
        ReviewStatus = status;
        UpdatedAt = now;
    }
}
