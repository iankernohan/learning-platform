namespace PersonalLearning.Api.RetrievalItems;

public sealed record UpdateRetrievalItemRequest(
    string? Prompt,
    string? ExerciseType,
    string? ReferenceAnswer,
    string? EvaluationRubric);

public sealed record RetrievalItemResponse(
    Guid Id,
    Guid SourceId,
    string Prompt,
    string ExerciseType,
    string ReferenceAnswer,
    string EvaluationRubric,
    IReadOnlyList<RetrievalItemConceptResponse> Concepts,
    RetrievalItemRelationshipResponse? Relationship,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RetrievalItemConceptResponse(Guid ConceptId, string Evidence);

public sealed record RetrievalItemRelationshipResponse(Guid RelationshipId, string Evidence);
