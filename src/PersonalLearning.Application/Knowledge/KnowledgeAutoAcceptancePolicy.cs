namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeAutoAcceptancePolicy
{
    public bool IsEligible(ExtractedConcept concept, string originalContent) =>
        concept.Confidence >= 0.85 &&
        concept.ReviewFlags.Count == 0 &&
        concept.Evidence.Contains(concept.Definition, StringComparison.Ordinal) &&
        originalContent.Contains(concept.Evidence, StringComparison.Ordinal);
}
