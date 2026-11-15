using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.Knowledge;

public sealed record KnowledgeExtractionContract(
    string Version,
    IReadOnlyList<ExtractedConcept> Concepts,
    IReadOnlyList<ExtractedRelationship> Relationships);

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
