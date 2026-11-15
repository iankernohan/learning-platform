using System.Text.Json;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeReviewService(
    ICurrentUser currentUser,
    ILearningSourceRepository sourceRepository,
    IKnowledgeRepository knowledgeRepository)
{
    public async Task<KnowledgeGraph?> GetBySourceAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        var source = await sourceRepository.FindByIdAndUserAsync(
            sourceId,
            currentUser.Subject,
            cancellationToken);
        return source is null
            ? null
            : await knowledgeRepository.GetBySourceAndUserAsync(sourceId, currentUser.Subject, cancellationToken);
    }

    public async Task<bool> CorrectConceptAsync(
        Guid conceptId,
        string name,
        string definition,
        string? explanation,
        string? applicationEvidence,
        bool applicationEvidenceProvided,
        CancellationToken cancellationToken)
    {
        var concept = await knowledgeRepository.FindConceptByIdAndUserAsync(
            conceptId,
            currentUser.Subject,
            cancellationToken);
        if (concept is null)
        {
            return false;
        }

        var correctedApplicationEvidence = applicationEvidenceProvided
            ? applicationEvidence
            : concept.ApplicationEvidence;
        if (applicationEvidenceProvided && applicationEvidence is not null)
        {
            if (string.IsNullOrWhiteSpace(applicationEvidence) ||
                applicationEvidence.Length > KnowledgeConcept.MaxApplicationEvidenceLength)
            {
                throw new KnowledgeApplicationEvidenceValidationException();
            }

            var source = await sourceRepository.FindByIdAndUserAsync(
                concept.SourceId,
                currentUser.Subject,
                cancellationToken);
            if (source is null)
            {
                return false;
            }

            if (!source.OriginalContent.Contains(applicationEvidence, StringComparison.Ordinal))
            {
                throw new KnowledgeApplicationEvidenceValidationException();
            }
        }

        var oldValue = JsonSerializer.Serialize(new
        {
            concept.Name,
            concept.Definition,
            concept.Explanation,
            concept.ApplicationEvidence
        });
        var newValue = JsonSerializer.Serialize(new
        {
            name,
            definition,
            explanation,
            ApplicationEvidence = correctedApplicationEvidence
        });
        concept.Correct(name, definition, explanation, DateTimeOffset.UtcNow, correctedApplicationEvidence);
        var reviewEvent = CreateEvent(
            concept.UserId,
            concept.SourceId,
            concept.Id,
            null,
            KnowledgeReviewAction.Correct,
            oldValue,
            newValue,
            null);
        await knowledgeRepository.SaveConceptReviewAsync(concept, reviewEvent, cancellationToken);
        return true;
    }

    public async Task<bool> ReviewConceptAsync(
        Guid conceptId,
        KnowledgeReviewAction action,
        string? note,
        CancellationToken cancellationToken)
    {
        var concept = await knowledgeRepository.FindConceptByIdAndUserAsync(
            conceptId,
            currentUser.Subject,
            cancellationToken);
        if (concept is null)
        {
            return false;
        }

        var status = GetReviewStatus(action, note);
        var oldValue = concept.ReviewStatus.ToString();
        concept.SetReviewStatus(status, DateTimeOffset.UtcNow);
        await knowledgeRepository.SaveConceptReviewAsync(
            concept,
            CreateEvent(concept.UserId, concept.SourceId, concept.Id, null, action, oldValue, status.ToString(), note),
            cancellationToken);
        return true;
    }

    public async Task<bool> CorrectRelationshipAsync(
        Guid relationshipId,
        KnowledgeRelationshipType type,
        CancellationToken cancellationToken)
    {
        var relationship = await knowledgeRepository.FindRelationshipByIdAndUserAsync(
            relationshipId,
            currentUser.Subject,
            cancellationToken);
        if (relationship is null)
        {
            return false;
        }

        var oldValue = relationship.Type.ToString();
        relationship.Correct(type, DateTimeOffset.UtcNow);
        await knowledgeRepository.SaveRelationshipReviewAsync(
            relationship,
            CreateEvent(
                relationship.UserId,
                relationship.SourceId,
                null,
                relationship.Id,
                KnowledgeReviewAction.Correct,
                oldValue,
                type.ToString(),
                null),
            cancellationToken);
        return true;
    }

    public async Task<bool> ReviewRelationshipAsync(
        Guid relationshipId,
        KnowledgeReviewAction action,
        string? note,
        CancellationToken cancellationToken)
    {
        var relationship = await knowledgeRepository.FindRelationshipByIdAndUserAsync(
            relationshipId,
            currentUser.Subject,
            cancellationToken);
        if (relationship is null)
        {
            return false;
        }

        var status = GetReviewStatus(action, note);
        var oldValue = relationship.ReviewStatus.ToString();
        relationship.SetReviewStatus(status, DateTimeOffset.UtcNow);
        await knowledgeRepository.SaveRelationshipReviewAsync(
            relationship,
            CreateEvent(
                relationship.UserId,
                relationship.SourceId,
                null,
                relationship.Id,
                action,
                oldValue,
                status.ToString(),
                note),
            cancellationToken);
        return true;
    }

    private KnowledgeReviewEvent CreateEvent(
        string userId,
        Guid sourceId,
        Guid? conceptId,
        Guid? relationshipId,
        KnowledgeReviewAction action,
        string oldValue,
        string newValue,
        string? note) =>
        new(userId, sourceId, conceptId, relationshipId, action, KnowledgeReviewActor.User, oldValue, newValue, note, DateTimeOffset.UtcNow);

    private static KnowledgeReviewStatus GetReviewStatus(KnowledgeReviewAction action, string? note)
    {
        return action switch
        {
            KnowledgeReviewAction.Accept => KnowledgeReviewStatus.Accepted,
            KnowledgeReviewAction.Reject => KnowledgeReviewStatus.Rejected,
            KnowledgeReviewAction.Clarify when !string.IsNullOrWhiteSpace(note) =>
                KnowledgeReviewStatus.ClarificationRequested,
            KnowledgeReviewAction.Clarify => throw new ArgumentException("A clarification note is required.", nameof(note)),
            _ => throw new ArgumentException("The review action is not supported.", nameof(action))
        };
    }
}

public sealed class KnowledgeApplicationEvidenceValidationException : Exception
{
    public KnowledgeApplicationEvidenceValidationException()
        : base("Application evidence must be a non-empty excerpt of the concept's original source.")
    {
    }
}
