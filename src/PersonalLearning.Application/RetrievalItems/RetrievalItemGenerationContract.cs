using System.Text.Json.Serialization;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.RetrievalItems;

public sealed record RetrievalItemGenerationContract(
    string Version,
    IReadOnlyList<GeneratedRetrievalItem> Items);

public sealed record GeneratedRetrievalItem(
    string ExerciseType,
    IReadOnlyList<Guid> ConceptIds,
    Guid? RelationshipId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Prompt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ReferenceAnswer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? EvaluationRubric = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Evidence = null);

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
    public const string Current = "1.4";
}
