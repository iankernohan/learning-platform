using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.RetrievalItems;

public sealed record RetrievalItemGenerationContract(
    string Version,
    IReadOnlyList<GeneratedRetrievalItem> Items);

public sealed record GeneratedRetrievalItem(
    string ExerciseType,
    IReadOnlyList<Guid> ConceptIds,
    Guid? RelationshipId = null);

public sealed record ApprovedRetrievalConcept(
    Guid Id,
    string Name,
    string Definition,
    string? Explanation,
    string Evidence,
    string? ApplicationEvidence = null);

public sealed record ApprovedRetrievalConnection(
    Guid Id,
    Guid FromConceptId,
    Guid ToConceptId,
    KnowledgeRelationshipType Type,
    string Evidence);

public sealed record RetrievalItemGenerationRequest(
    Guid SourceId,
    string OriginalContent,
    IReadOnlyList<ApprovedRetrievalConcept> Concepts,
    IReadOnlyList<ApprovedRetrievalConnection> Connections);

public static class RetrievalItemGenerationVersions
{
    public const string Current = "1.3";
}
