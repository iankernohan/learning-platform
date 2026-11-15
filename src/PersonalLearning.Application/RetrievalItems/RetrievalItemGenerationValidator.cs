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

        if (approvedConcepts.Select(concept => concept.Id).Distinct().Count() != approvedConcepts.Count ||
            approvedConcepts.Any(concept =>
                concept.Id == Guid.Empty ||
                !IsText(concept.Name, 200) ||
                !IsText(concept.Definition, 4_000) ||
                (concept.Explanation is not null && !IsText(concept.Explanation, 4_000)) ||
                !IsText(concept.Evidence, 1_000) ||
                !originalContent.Contains(concept.Evidence, StringComparison.Ordinal)))
        {
            throw new RetrievalItemGenerationValidationException();
        }

        var conceptsById = approvedConcepts.ToDictionary(concept => concept.Id);
        var itemKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in contract.Items)
        {
            if (item is null ||
                !Enum.TryParse<RetrievalExerciseType>(item.ExerciseType, ignoreCase: false, out var type) ||
                !Enum.IsDefined(type) ||
                Enum.GetName(type) != item.ExerciseType ||
                item.ConceptIds is null ||
                item.ConceptIds.Count is < 1 or > 5 ||
                item.ConceptIds.Distinct().Count() != item.ConceptIds.Count ||
                item.ConceptIds.Any(conceptId => !conceptsById.ContainsKey(conceptId)) ||
                (type == RetrievalExerciseType.Connection && item.ConceptIds.Count < 2) ||
                (type != RetrievalExerciseType.Connection && item.ConceptIds.Count != 1) ||
                !itemKeys.Add(CreateItemKey(type, item.ConceptIds)))
            {
                throw new RetrievalItemGenerationValidationException();
            }

            var selectedConcepts = item.ConceptIds.Select(conceptId => conceptsById[conceptId]).ToArray();
            if (!IsValidGeneratedContent(type, selectedConcepts))
            {
                throw new RetrievalItemGenerationValidationException();
            }
        }
    }

    public static string CreatePrompt(RetrievalExerciseType type, IReadOnlyList<ApprovedRetrievalConcept> concepts)
    {
        var names = string.Join(", ", concepts.Select(concept => concept.Name));
        return type switch
        {
            RetrievalExerciseType.Recall => $"What is {names}?",
            RetrievalExerciseType.Explanation => $"Explain {names} in your own words.",
            RetrievalExerciseType.Application => $"What application of {names} is described by the approved knowledge?",
            RetrievalExerciseType.Connection =>
                $"Can {names} be connected based on the approved knowledge? If not, explain what is missing.",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
    }

    public static string CreateReferenceAnswer(IReadOnlyList<ApprovedRetrievalConcept> concepts) =>
        string.Join(Environment.NewLine, concepts.Select(concept => concept.Evidence));

    public static string CreateEvaluationRubric(RetrievalExerciseType type) =>
        type switch
        {
            RetrievalExerciseType.Recall => "Award credit when the answer accurately states the approved definition.",
            RetrievalExerciseType.Explanation => "Award credit when the answer accurately explains the approved concept.",
            RetrievalExerciseType.Application => "Award credit when the application is consistent with the approved concept.",
            RetrievalExerciseType.Connection =>
                "Award credit only for a connection supported by all linked approved concepts; noting no supported connection is valid.",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    private static bool IsValidGeneratedContent(
        RetrievalExerciseType type,
        IReadOnlyList<ApprovedRetrievalConcept> concepts)
    {
        var prompt = CreatePrompt(type, concepts);
        var answer = CreateReferenceAnswer(concepts);
        var rubric = CreateEvaluationRubric(type);
        return IsText(prompt, 2_000) && IsText(answer, 4_000) && IsText(rubric, 4_000);
    }

    private static bool IsText(string? value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private static string CreateItemKey(RetrievalExerciseType type, IReadOnlyList<Guid> conceptIds) =>
        $"{type}\0{string.Join(',', conceptIds.Order())}";
}

public sealed class RetrievalItemGenerationValidationException : Exception
{
    public RetrievalItemGenerationValidationException()
        : base("The generator output did not satisfy the supported retrieval item contract.")
    {
    }
}
