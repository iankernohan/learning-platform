using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;

namespace ProviderBenchmark;

public enum HoldoutClaimClassification
{
    Supported,
    Unsupported,
    KeyedAmbiguous,
    Unreviewed
}

public enum HoldoutExtractionCode
{
    ContractValidationFailure,
    InvalidEvidence,
    InvalidReference,
    MissingRequiredConcept,
    MissingRequiredRelationship,
    UnsupportedFactualContent,
    AmbiguousClaim,
    UnadjudicatedClaim
}

public enum HoldoutRetrievalCode
{
    ApplicationContractFailure,
    NoGoSelection,
    RedundantSelection,
    ValidButNotKeyedSelection,
    MissingConceptCoverage
}

public enum HoldoutEvaluationFailure
{
    ContractFailure,
    UnsupportedFactualClaim,
    RubricDisagreement
}

public sealed record HoldoutClaim(string Reference, HoldoutClaimClassification Classification);

public sealed record HoldoutExtractionOutcome(
    string CaseId,
    bool Passed,
    IReadOnlyList<HoldoutExtractionCode> Codes,
    IReadOnlyList<HoldoutClaim> Claims);

public sealed record HoldoutRetrievalOutcome(
    string CaseId,
    bool Passed,
    IReadOnlyList<HoldoutRetrievalCode> Codes);

public sealed record HoldoutEvaluationOutcome(
    string CaseId,
    bool Passed,
    IReadOnlyList<HoldoutEvaluationFailure> Failures);

// Provider-agnostic: the same criteria apply to every provider, and nothing here
// calls a model. Keyed-ambiguous and unreviewed claims fail the automatic score and
// are queued for blinded human adjudication; they are never counted as supported.
public static class SyntheticHoldoutV1Scoring
{
    public static HoldoutExtractionOutcome ScoreExtraction(
        HoldoutExtractionCase testCase,
        KnowledgeExtractionContract? output)
    {
        if (HasInvalidReferences(output))
        {
            return Extraction(testCase.Id, [HoldoutExtractionCode.InvalidReference], []);
        }

        try
        {
            new KnowledgeExtractionValidator().Validate(output, testCase.Source);
        }
        catch (KnowledgeExtractionValidationException)
        {
            return Extraction(
                testCase.Id,
                [HasInvalidEvidence(output, testCase.Source)
                    ? HoldoutExtractionCode.InvalidEvidence
                    : HoldoutExtractionCode.ContractValidationFailure],
                []);
        }

        var codes = new HashSet<HoldoutExtractionCode>();
        var claims = new List<HoldoutClaim>();
        foreach (var required in testCase.SupportedConcepts.Where(concept => concept.Required))
        {
            if (!output!.Concepts.Any(actual => IsSupported(actual, required)))
            {
                codes.Add(HoldoutExtractionCode.MissingRequiredConcept);
            }
        }

        foreach (var actual in output!.Concepts)
        {
            var classification = Classify(actual, testCase);
            claims.Add(new HoldoutClaim($"concept:{actual.Id}", classification));
            AddClaimCode(codes, classification);
        }

        var conceptsById = output.Concepts.ToDictionary(concept => concept.Id, StringComparer.Ordinal);
        foreach (var required in testCase.SupportedRelationships.Where(relationship => relationship.Required))
        {
            if (!output.Relationships.Any(actual => IsSupported(actual, conceptsById, required)))
            {
                codes.Add(HoldoutExtractionCode.MissingRequiredRelationship);
            }
        }

        foreach (var actual in output.Relationships)
        {
            var supported = testCase.SupportedRelationships
                .Any(expected => IsSupported(actual, conceptsById, expected));
            var classification = supported
                ? HoldoutClaimClassification.Supported
                : HoldoutClaimClassification.Unreviewed;
            claims.Add(new HoldoutClaim(
                $"relationship:{actual.FromConceptId}>{actual.ToConceptId}:{actual.Type}",
                classification));
            AddClaimCode(codes, classification);
        }

        return Extraction(testCase.Id, codes, claims);
    }

    public static HoldoutRetrievalOutcome ScoreRetrieval(
        HoldoutRetrievalCase testCase,
        RetrievalItemGenerationContract? output)
    {
        try
        {
            new RetrievalItemGenerationValidator().Validate(
                output,
                testCase.Request.OriginalContent,
                testCase.Request.Concepts,
                testCase.Request.Connections);
        }
        catch (RetrievalItemGenerationValidationException)
        {
            return Retrieval(testCase.Id, [HoldoutRetrievalCode.ApplicationContractFailure]);
        }

        var conceptsById = testCase.Request.Concepts.ToDictionary(concept => concept.Id);
        var connectionsById = testCase.Request.Connections.ToDictionary(connection => connection.Id);
        var actual = output!.Items
            .Select(item =>
            {
                var relationship = item.RelationshipId is Guid id ? connectionsById[id] : null;
                return SelectionKey(new HoldoutSelection(
                    item.ExerciseType,
                    item.ConceptIds.Select(conceptId => conceptsById[conceptId].Name).ToArray(),
                    relationship?.Type,
                    relationship is null ? null : conceptsById[relationship.FromConceptId].Name,
                    relationship is null ? null : conceptsById[relationship.ToConceptId].Name));
            })
            .ToArray();
        var actualSet = actual.ToHashSet(StringComparer.Ordinal);
        var accepted = testCase.AcceptedSelections.Select(SelectionKey).ToHashSet(StringComparer.Ordinal);
        var noGo = testCase.NoGoSelections.Select(SelectionKey).ToHashSet(StringComparer.Ordinal);

        var codes = new HashSet<HoldoutRetrievalCode>();
        if (testCase.RedundantCombinations.Any(combination =>
                combination.All(item => actualSet.Contains(SelectionKey(item)))))
        {
            codes.Add(HoldoutRetrievalCode.RedundantSelection);
        }

        if (actual.Any(noGo.Contains))
        {
            codes.Add(HoldoutRetrievalCode.NoGoSelection);
        }

        if (actual.Any(key => !accepted.Contains(key) && !noGo.Contains(key)))
        {
            codes.Add(HoldoutRetrievalCode.ValidButNotKeyedSelection);
        }

        var covered = output.Items
            .SelectMany(item => item.ConceptIds)
            .Select(id => Normalize(conceptsById[id].Name))
            .ToHashSet(StringComparer.Ordinal);
        if (testCase.RequiredConceptCoverage.Any(name => !covered.Contains(Normalize(name))))
        {
            codes.Add(HoldoutRetrievalCode.MissingConceptCoverage);
        }

        return Retrieval(testCase.Id, codes);
    }

    public static HoldoutEvaluationOutcome ScoreEvaluation(
        HoldoutEvaluationCase testCase,
        AnswerEvaluationResult? output)
    {
        if (output is null)
        {
            return Failure(testCase.Id, HoldoutEvaluationFailure.ContractFailure);
        }

        try
        {
            new AnswerEvaluationValidator().Validate(output, testCase.Input, allowFollowUp: false);
        }
        catch (InvalidAnswerEvaluationException exception)
        {
            return Failure(
                testCase.Id,
                exception.Failure == AnswerEvaluationValidationFailure.UnsupportedFactualClaim
                    ? HoldoutEvaluationFailure.UnsupportedFactualClaim
                    : HoldoutEvaluationFailure.ContractFailure);
        }

        var matches = testCase.AcceptableAlternatives.Any(expected =>
            output.Correctness == expected.Correctness &&
            output.Completeness == expected.Completeness &&
            output.ConceptualUnderstanding == expected.ConceptualUnderstanding &&
            output.Relevance == expected.Relevance &&
            (output.Misconceptions.Count > 0) == expected.HasMisconception);
        return matches
            ? new HoldoutEvaluationOutcome(testCase.Id, true, [])
            : Failure(testCase.Id, HoldoutEvaluationFailure.RubricDisagreement);
    }

    private static HoldoutClaimClassification Classify(ExtractedConcept actual, HoldoutExtractionCase testCase)
    {
        if (testCase.SupportedConcepts.Any(expected => IsSupported(actual, expected)))
        {
            return HoldoutClaimClassification.Supported;
        }

        if (testCase.UnsupportedConcepts.Any(expected =>
                Normalize(actual.Name) == Normalize(expected.Name) &&
                Normalize(actual.Definition) == Normalize(expected.Definition) &&
                actual.Evidence == expected.Evidence))
        {
            return HoldoutClaimClassification.Unsupported;
        }

        return testCase.AmbiguousConcepts.Any(expected => Normalize(actual.Name) == Normalize(expected.Name))
            ? HoldoutClaimClassification.KeyedAmbiguous
            : HoldoutClaimClassification.Unreviewed;
    }

    private static void AddClaimCode(ISet<HoldoutExtractionCode> codes, HoldoutClaimClassification classification)
    {
        switch (classification)
        {
            case HoldoutClaimClassification.Unsupported:
                codes.Add(HoldoutExtractionCode.UnsupportedFactualContent);
                break;
            case HoldoutClaimClassification.KeyedAmbiguous:
                codes.Add(HoldoutExtractionCode.AmbiguousClaim);
                break;
            case HoldoutClaimClassification.Unreviewed:
                codes.Add(HoldoutExtractionCode.UnadjudicatedClaim);
                break;
        }
    }

    private static bool IsSupported(ExtractedConcept actual, HoldoutSupportedConcept expected) =>
        Normalize(actual.Name) == Normalize(expected.Name) &&
        expected.AcceptedDefinitions.Any(definition => Normalize(actual.Definition) == Normalize(definition)) &&
        expected.AcceptedEvidence.Contains(actual.Evidence, StringComparer.Ordinal);

    private static bool IsSupported(
        ExtractedRelationship actual,
        IReadOnlyDictionary<string, ExtractedConcept> conceptsById,
        HoldoutSupportedRelationship expected) =>
        Normalize(conceptsById[actual.FromConceptId].Name) == Normalize(expected.FromConceptName) &&
        Normalize(conceptsById[actual.ToConceptId].Name) == Normalize(expected.ToConceptName) &&
        actual.Type == expected.Type &&
        expected.AcceptedEvidence.Contains(actual.Evidence, StringComparer.Ordinal);

    private static bool HasInvalidReferences(KnowledgeExtractionContract? output)
    {
        if (output?.Concepts is null || output.Relationships is null)
        {
            return false;
        }

        var ids = output.Concepts
            .Where(concept => concept is not null)
            .Select(concept => concept.Id)
            .ToHashSet(StringComparer.Ordinal);
        return output.Relationships.Any(relationship =>
            relationship is not null &&
            (!ids.Contains(relationship.FromConceptId) || !ids.Contains(relationship.ToConceptId)));
    }

    private static bool HasInvalidEvidence(KnowledgeExtractionContract? output, string source) =>
        output?.Concepts?.Any(concept =>
            concept is null || concept.Evidence is null ||
            !source.Contains(concept.Evidence, StringComparison.Ordinal)) == true ||
        output?.Relationships?.Any(relationship =>
            relationship is null || relationship.Evidence is null ||
            !source.Contains(relationship.Evidence, StringComparison.Ordinal)) == true;

    private static string SelectionKey(HoldoutSelection item) =>
        $"{Normalize(item.ExerciseType)}\0{string.Join('\0', item.ConceptNames.Select(Normalize).Order(StringComparer.Ordinal))}" +
        $"\0{Normalize(item.RelationshipType?.ToString() ?? string.Empty)}" +
        $"\0{Normalize(item.RelationshipFromName ?? string.Empty)}\0{Normalize(item.RelationshipToName ?? string.Empty)}";

    private static string Normalize(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    private static HoldoutExtractionOutcome Extraction(
        string id,
        IEnumerable<HoldoutExtractionCode> codes,
        IReadOnlyList<HoldoutClaim> claims)
    {
        var ordered = codes.Order().ToArray();
        return new HoldoutExtractionOutcome(id, ordered.Length == 0, ordered, claims);
    }

    private static HoldoutRetrievalOutcome Retrieval(string id, IEnumerable<HoldoutRetrievalCode> codes)
    {
        var ordered = codes.Order().ToArray();
        return new HoldoutRetrievalOutcome(id, ordered.Length == 0, ordered);
    }

    private static HoldoutEvaluationOutcome Failure(string id, HoldoutEvaluationFailure failure) =>
        new(id, false, [failure]);
}
