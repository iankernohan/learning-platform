namespace PersonalLearning.Api.RetrievalItems;

public sealed record RetrievalItemResponse(
    Guid Id,
    Guid SourceId,
    string Prompt,
    string ExerciseType,
    string ReferenceAnswer,
    string EvaluationRubric,
    IReadOnlyList<RetrievalItemConceptResponse> Concepts,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RetrievalItemConceptResponse(Guid ConceptId, string Evidence);
