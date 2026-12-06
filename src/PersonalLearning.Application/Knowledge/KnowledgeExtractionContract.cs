using System.Text.Json.Serialization;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.Knowledge;

public sealed record KnowledgeExtractionContract(
    string Version,
    IReadOnlyList<ExtractedConcept> Concepts,
    IReadOnlyList<ExtractedRelationship> Relationships,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SuggestedSubject = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SuggestedTopic = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? SuggestedTags = null);

public sealed record ExtractedConcept(
    string Id,
    string Name,
    string Definition,
    string? Explanation,
    string Evidence,
    double Confidence,
    IReadOnlyList<KnowledgeReviewFlag> ReviewFlags);

public sealed record ExtractedRelationship(
    string FromConceptId,
    string ToConceptId,
    KnowledgeRelationshipType Type,
    string Evidence,
    double Confidence,
    IReadOnlyList<KnowledgeReviewFlag> ReviewFlags);

public sealed record KnowledgeExtractionRequest(
    Guid SourceId,
    string OriginalContent,
    string? Subject,
    string? Topic);

public static class KnowledgeExtractionVersions
{
    public const string Current = "1.0";
}
