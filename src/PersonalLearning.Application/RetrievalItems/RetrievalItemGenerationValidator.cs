using System.Text.RegularExpressions;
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
                !IsGrounded(item, conceptsById, originalContent) ||
                !itemKeys.Add(CreateItemKey(item, type)))
            {
                throw new RetrievalItemGenerationValidationException();
            }

        }
    }

    private static bool IsGrounded(
        GeneratedRetrievalItem item,
        IReadOnlyDictionary<Guid, ApprovedRetrievalConcept> conceptsById,
        string originalContent)
    {
        if (item.Grounding is null ||
            item.Grounding.Count is < 3 or > 15 ||
            item.Grounding.Any(grounding => grounding is null || !Enum.IsDefined(grounding.Field)) ||
            item.Provenance.Any(provenance => !IsValidEvidence(provenance, conceptsById, originalContent)))
        {
            return false;
        }

        foreach (var field in Enum.GetValues<RetrievalItemGroundedField>())
        {
            var fieldContent = GetFieldContent(item, field);
            var fieldGrounding = item.Grounding.Where(grounding => grounding.Field == field).ToArray();
            if (fieldGrounding.Length == 0 ||
                fieldGrounding.Select(grounding => grounding.ConceptId).Distinct().Count() != fieldGrounding.Length ||
                fieldGrounding.Any(grounding =>
                    !item.Provenance.Any(provenance => provenance.ConceptId == grounding.ConceptId) ||
                    !conceptsById.TryGetValue(grounding.ConceptId, out var concept) ||
                    !IsValidEvidence(
                        new GeneratedRetrievalEvidence(grounding.ConceptId, grounding.Evidence),
                        conceptsById,
                        originalContent) ||
                    !HasConceptAnchor(fieldContent, concept, grounding.Evidence)))
            {
                return false;
            }
        }

        return item.Grounding
            .Select(grounding => grounding.Field)
            .Distinct()
            .Count() == Enum.GetValues<RetrievalItemGroundedField>().Length;
    }

    private static bool IsValidEvidence(
        GeneratedRetrievalEvidence? provenance,
        IReadOnlyDictionary<Guid, ApprovedRetrievalConcept> conceptsById,
        string originalContent) =>
        provenance is not null &&
        conceptsById.TryGetValue(provenance.ConceptId, out var concept) &&
        IsText(provenance.Evidence, 1_000) &&
        originalContent.Contains(provenance.Evidence, StringComparison.Ordinal) &&
        (concept.Evidence.Contains(provenance.Evidence, StringComparison.Ordinal) ||
         provenance.Evidence.Contains(concept.Evidence, StringComparison.Ordinal));

    private static bool HasConceptAnchor(
        string fieldContent,
        ApprovedRetrievalConcept concept,
        string evidence)
    {
        var fieldTokens = GetTokens(fieldContent);
        var supportingTokens = GetTokens($"{concept.Name} {concept.Definition} {concept.Explanation} {evidence}");
        return supportingTokens.Any(fieldTokens.Contains);
    }

    private static HashSet<string> GetTokens(string text) =>
        Regex.Matches(text, @"[\p{L}\p{N}]+")
            .Select(match => match.Value)
            .Where(token => token.Length >= 2 && !StopWords.Contains(token))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string GetFieldContent(GeneratedRetrievalItem item, RetrievalItemGroundedField field) =>
        field switch
        {
            RetrievalItemGroundedField.Prompt => item.Prompt,
            RetrievalItemGroundedField.ReferenceAnswer => item.ReferenceAnswer,
            RetrievalItemGroundedField.EvaluationRubric => item.EvaluationRubric,
            _ => string.Empty
        };

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "are", "as", "at", "be", "been", "being", "but", "by", "can", "could",
        "did", "do", "does", "for", "from", "had", "has", "have", "he", "her", "here", "him",
        "his", "how", "i", "if", "in", "into", "is", "it", "its", "may", "might", "more", "most",
        "no", "not", "of", "on", "or", "our", "out", "shall", "she", "should", "so", "than",
        "that", "the", "their", "them", "then", "there", "these", "they", "this", "those", "through",
        "to", "too", "under", "up", "us", "was", "we", "were", "what", "when", "where", "which",
        "while", "who", "whom", "why", "will", "with", "would", "you", "your"
    };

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
