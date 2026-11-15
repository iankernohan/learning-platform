namespace PersonalLearning.Application.RetrievalItems;

public sealed record RetrievalItemGenerationContract(
    string Version,
    IReadOnlyList<GeneratedRetrievalItem> Items);

public sealed record GeneratedRetrievalItem(
    string ExerciseType,
    IReadOnlyList<Guid> ConceptIds);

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
    public const string Current = "1.2";
}
