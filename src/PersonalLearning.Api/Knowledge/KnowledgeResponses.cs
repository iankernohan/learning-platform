using System.Text.Json.Serialization;

namespace PersonalLearning.Api.Knowledge;

public sealed record KnowledgeGraphResponse(
    KnowledgeConceptResponse[] Concepts,
    KnowledgeRelationshipResponse[] Relationships,
    KnowledgeReviewEventResponse[] ReviewHistory);

public sealed record KnowledgeConceptResponse(
    Guid Id,
    Guid SourceId,
    string Name,
    string Definition,
    string? Explanation,
    string Evidence,
    string? ApplicationEvidence,
    double Confidence,
    string[] ReviewFlags,
    string ReviewStatus,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record KnowledgeRelationshipResponse(
    Guid Id,
    Guid SourceId,
    Guid FromConceptId,
    Guid ToConceptId,
    string Type,
    string Evidence,
    double Confidence,
    string[] ReviewFlags,
    string ReviewStatus,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record KnowledgeReviewEventResponse(
    Guid Id,
    Guid? ConceptId,
    Guid? RelationshipId,
    string Action,
    string Actor,
    string OldValue,
    string NewValue,
    string? Note,
    string UserId,
    DateTimeOffset CreatedAt);

public sealed class CorrectKnowledgeConceptRequest
{
    private string? _applicationEvidence;

    public string? Name { get; init; }

    public string? Definition { get; init; }

    public string? Explanation { get; init; }

    public string? ApplicationEvidence
    {
        get => _applicationEvidence;
        init
        {
            _applicationEvidence = value;
            HasApplicationEvidence = true;
        }
    }

    [JsonIgnore]
    public bool HasApplicationEvidence { get; private set; }
}

public sealed record CorrectKnowledgeRelationshipRequest(string? Type);

public sealed record ClarifyKnowledgeRequest(string? Note);
