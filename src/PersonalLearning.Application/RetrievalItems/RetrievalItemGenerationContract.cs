namespace PersonalLearning.Application.RetrievalItems;

public sealed record RetrievalItemGenerationContract(
    string Version,
    IReadOnlyList<GeneratedRetrievalItem> Items);

public sealed record GeneratedRetrievalItem(
    string Prompt,
    string ExerciseType,
    string ReferenceAnswer,
    string EvaluationRubric,
    IReadOnlyList<GeneratedRetrievalEvidence> Provenance);

public sealed record GeneratedRetrievalEvidence(Guid ConceptId, string Evidence);

public sealed record ApprovedRetrievalConcept(
    Guid Id,
    string Name,
    string Definition,
    string? Explanation,
    string Evidence);

public sealed record RetrievalItemGenerationRequest(
    Guid SourceId,
    string OriginalContent,
    IReadOnlyList<ApprovedRetrievalConcept> Concepts);

public static class RetrievalItemGenerationVersions
{
    public const string Current = "1.0";
}
