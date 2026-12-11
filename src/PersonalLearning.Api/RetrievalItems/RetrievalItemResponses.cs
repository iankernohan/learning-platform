namespace PersonalLearning.Api.RetrievalItems;

public sealed record UpdateRetrievalItemRequest(
    string? Prompt,
    string? ExerciseType,
    string? ReferenceAnswer,
    string? EvaluationRubric);

public sealed record RetrievalItemScheduleResponse(
    string State,
    DateTimeOffset Due,
    DateTimeOffset? LastReview,
    double? Stability,
    double? Difficulty);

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
    DateTimeOffset UpdatedAt,
    RetrievalItemScheduleResponse? Schedule = null);

public sealed record RetrievalItemConceptResponse(Guid ConceptId, string Evidence);

public sealed record RetrievalItemRelationshipResponse(Guid RelationshipId, string Evidence);
