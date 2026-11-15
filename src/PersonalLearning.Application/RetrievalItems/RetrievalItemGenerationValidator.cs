using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class RetrievalItemGenerationValidator
{
    public void Validate(
        RetrievalItemGenerationContract? contract,
        string originalContent,
        IReadOnlyCollection<ApprovedRetrievalConcept> approvedConcepts)
    {
        if (contract is null ||
            contract.Version != RetrievalItemGenerationVersions.Current ||
            contract.Items is null ||
            contract.Items.Count is < 1 or > 50 ||
            string.IsNullOrEmpty(originalContent) ||
            approvedConcepts is null ||
            approvedConcepts.Count == 0)
        {
            throw new RetrievalItemGenerationValidationException();
        }

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var itemKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in contract.Items)
        {
            if (item is null ||
                !IsText(item.Prompt, 2_000) ||
                !IsText(item.ReferenceAnswer, 4_000) ||
                !IsText(item.EvaluationRubric, 4_000) ||
                !Enum.TryParse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false, out var type) ||
                !Enum.IsDefined(type) ||
                Enum.GetName(type) != item.ExerciseType ||
                item.Provenance is null ||
                item.Provenance.Count is < 1 or > 5 ||
                (type == RetrievalExerciseType.Connection && item.Provenance.Count < 2) ||
                item.Provenance.Any(evidence => evidence is null) ||
                item.Provenance.Select(evidence => evidence?.ConceptId).Distinct().Count() != item.Provenance.Count ||
                !itemKeys.Add(CreateItemKey(item, type)))
            {
                throw new RetrievalItemGenerationValidationException();
            }

            foreach (var provenance in item.Provenance)
            {
                if (provenance is null ||
                    !conceptsById.TryGetValue(provenance.ConceptId, out var concept) ||
                    !IsText(provenance.Evidence, 1_000) ||
                    !originalContent.Contains(provenance.Evidence, StringComparison.Ordinal) ||
                    !(concept.Evidence.Contains(provenance.Evidence, StringComparison.Ordinal) ||
                      provenance.Evidence.Contains(concept.Evidence, StringComparison.Ordinal)))
                {
                    throw new RetrievalItemGenerationValidationException();
                }
            }
        }
    }

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static string CreateItemKey(GeneratedRetrievalItem item, RetrievalExerciseType type) =>
        $"{type}\0{item.Prompt.Trim()}\0{string.Join(',', item.Provenance.Select(item => item.ConceptId).Order())}";
}

public sealed class RetrievalItemGenerationValidationException : Exception
{
    public RetrievalItemGenerationValidationException()
        : base("The generator output did not satisfy the supported retrieval item contract.")
    {
    }
}
