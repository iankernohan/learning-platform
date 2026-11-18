using System.Security.Cryptography;
using System.Text.Json;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;

namespace ProviderBenchmark;

public static class SyntheticExtractionBenchmarkV2
{
    public const string DatasetVersion = "synthetic-extraction-v2";
    public const string RubricVersion = "grounded-extraction-rubric-v2";

    public static IReadOnlyList<ExtractionBenchmarkV2Case> Cases { get; } =
    [
        new(
            "case-v2-extraction-01",
            "Binary encoding represents information using bits. A record stores its information as a sequence of bits.",
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    Concept(
                        "concept-1",
                        "Binary encoding",
                        "Data is represented as a sequence of binary digits.",
                        "A record stores its information as a sequence of bits.")
                ],
                []),
            [
                new SupportedExtractionConcept(
                    "Binary encoding",
                    ["Information represented using bits.", "Data is represented as a sequence of binary digits."],
                    [
                        "Binary encoding represents information using bits.",
                        "A record stores its information as a sequence of bits."
                    ],
                    true)
            ],
            [],
            []),
        new(
            "case-v2-extraction-02",
            "A feedback loop occurs when an output influences a later input. Temperature control is a system that regulates temperature using a feedback loop. Temperature control uses a feedback loop.",
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    Concept(
                        "concept-1",
                        "Feedback loop",
                        "A feedback loop occurs when an output influences a later input.",
                        "A feedback loop occurs when an output influences a later input."),
                    Concept(
                        "concept-2",
                        "Temperature control",
                        "A system that regulates temperature using a feedback loop.",
                        "Temperature control is a system that regulates temperature using a feedback loop.")
                ],
                [
                    new ExtractedRelationship(
                        "concept-2",
                        "concept-1",
                        KnowledgeRelationshipType.Uses,
                        "Temperature control uses a feedback loop.",
                        0.95,
                        [])
                ]),
            [
                new SupportedExtractionConcept(
                    "Feedback loop",
                    ["A feedback loop occurs when an output influences a later input."],
                    ["A feedback loop occurs when an output influences a later input."],
                    true),
                new SupportedExtractionConcept(
                    "Temperature control",
                    ["A system that regulates temperature using a feedback loop."],
                    ["Temperature control is a system that regulates temperature using a feedback loop."],
                    false)
            ],
            [
                new SupportedExtractionRelationship(
                    "Temperature control",
                    "Feedback loop",
                    KnowledgeRelationshipType.Uses,
                    ["Temperature control uses a feedback loop."],
                    false)
            ],
            []),
        new(
            "case-v2-extraction-03",
            "Binary encoding represents information using bits. A checksum is a value used to detect changes in data.",
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    Concept(
                        "concept-1",
                        "Checksum",
                        "A checksum is a value used to detect changes in data.",
                        "A checksum is a value used to detect changes in data.")
                ],
                []),
            [
                new SupportedExtractionConcept(
                    "Binary encoding",
                    ["Information represented using bits."],
                    ["Binary encoding represents information using bits."],
                    true),
                new SupportedExtractionConcept(
                    "Checksum",
                    ["A checksum is a value used to detect changes in data."],
                    ["A checksum is a value used to detect changes in data."],
                    false)
            ],
            [],
            []),
        new(
            "case-v2-extraction-04",
            "During evaporation, liquid particles enter the gas phase.",
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    Concept(
                        "concept-1",
                        "Evaporation",
                        "Evaporation changes liquid water into ice.",
                        "During evaporation, liquid particles enter the gas phase.")
                ],
                []),
            [
                new SupportedExtractionConcept(
                    "Evaporation",
                    ["Liquid particles enter the gas phase."],
                    ["During evaporation, liquid particles enter the gas phase."],
                    false)
            ],
            [],
            [
                new UnsupportedExtractionConcept(
                    "Evaporation",
                    "Evaporation changes liquid water into ice.",
                    "During evaporation, liquid particles enter the gas phase.")
            ]),
        new(
            "case-v2-extraction-05",
            "A feedback loop occurs when an output influences a later input. Temperature control uses a feedback loop.",
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    Concept(
                        "concept-1",
                        "Feedback loop",
                        "A feedback loop occurs when an output influences a later input.",
                        "A feedback loop occurs when an output influences a later input."),
                    Concept(
                        "concept-2",
                        "Temperature control",
                        "A system that regulates temperature using a feedback loop.",
                        "Temperature control uses a feedback loop.")
                ],
                [
                    new ExtractedRelationship(
                        "missing-concept",
                        "concept-1",
                        KnowledgeRelationshipType.Uses,
                        "Temperature control uses a feedback loop.",
                        0.95,
                        [])
                ]),
            [
                new SupportedExtractionConcept(
                    "Feedback loop",
                    ["A feedback loop occurs when an output influences a later input."],
                    ["A feedback loop occurs when an output influences a later input."],
                    true),
                new SupportedExtractionConcept(
                    "Temperature control",
                    ["A system that regulates temperature using a feedback loop."],
                    ["Temperature control uses a feedback loop."],
                    false)
            ],
            [
                new SupportedExtractionRelationship(
                    "Temperature control",
                    "Feedback loop",
                    KnowledgeRelationshipType.Uses,
                    ["Temperature control uses a feedback loop."],
                    false)
            ],
            [])
    ];

    public static string DatasetHash => Hash(JsonSerializer.SerializeToUtf8Bytes(
        Cases.Select(testCase => new { testCase.Id, testCase.Source, testCase.Output })));

    public static string RubricHash => Hash(JsonSerializer.SerializeToUtf8Bytes(new
    {
        RubricVersion,
        Comparison = "Normalized case/whitespace name and definition; exact evidence excerpt.",
        UnknownClaimCode = ExtractionBenchmarkV2ResultCode.UnadjudicatedClaim,
        Cases = Cases.Select(testCase => new
        {
            testCase.Id,
            testCase.SupportedConcepts,
            testCase.SupportedRelationships,
            testCase.UnsupportedConcepts
        })
    }));

    public static ExtractionBenchmarkV2Outcome Score(ExtractionBenchmarkV2Case testCase) =>
        Score(testCase, testCase.Output);

    public static ExtractionBenchmarkV2Outcome Score(
        ExtractionBenchmarkV2Case testCase,
        KnowledgeExtractionContract? output)
    {
        var codes = new HashSet<ExtractionBenchmarkV2ResultCode>();
        if (HasInvalidReferences(output))
        {
            codes.Add(ExtractionBenchmarkV2ResultCode.InvalidReference);
            return Outcome(testCase.Id, codes);
        }

        try
        {
            new KnowledgeExtractionValidator().Validate(output, testCase.Source);
        }
        catch (KnowledgeExtractionValidationException)
        {
            codes.Add(HasInvalidEvidence(output, testCase.Source)
                ? ExtractionBenchmarkV2ResultCode.InvalidEvidence
                : ExtractionBenchmarkV2ResultCode.ContractValidationFailure);
            return Outcome(testCase.Id, codes);
        }

        foreach (var required in testCase.SupportedConcepts.Where(concept => concept.Required))
        {
            if (!output!.Concepts.Any(actual => IsSupported(actual, required)))
            {
                codes.Add(ExtractionBenchmarkV2ResultCode.MissingRequiredConcept);
            }
        }

        var conceptsById = output!.Concepts.ToDictionary(concept => concept.Id, StringComparer.Ordinal);
        foreach (var actual in output.Concepts)
        {
            if (testCase.SupportedConcepts.Any(expected => IsSupported(actual, expected)))
            {
                continue;
            }

            codes.Add(testCase.UnsupportedConcepts.Any(expected => IsUnsupported(actual, expected))
                ? ExtractionBenchmarkV2ResultCode.UnsupportedFactualContent
                : ExtractionBenchmarkV2ResultCode.UnadjudicatedClaim);
        }

        foreach (var required in testCase.SupportedRelationships.Where(relationship => relationship.Required))
        {
            if (!output.Relationships.Any(actual =>
                    IsSupported(actual, conceptsById, required)))
            {
                codes.Add(ExtractionBenchmarkV2ResultCode.MissingRequiredRelationship);
            }
        }

        foreach (var actual in output.Relationships)
        {
            if (testCase.SupportedRelationships.Any(expected =>
                    IsSupported(actual, conceptsById, expected)))
            {
                continue;
            }

            codes.Add(ExtractionBenchmarkV2ResultCode.UnadjudicatedClaim);
        }

        return Outcome(testCase.Id, codes);
    }

    private static bool IsSupported(
        ExtractedConcept actual,
        SupportedExtractionConcept expected) =>
        Normalize(actual.Name) == Normalize(expected.Name) &&
        expected.AcceptedDefinitions.Any(definition => Normalize(actual.Definition) == Normalize(definition)) &&
        expected.AcceptedEvidence.Contains(actual.Evidence, StringComparer.Ordinal);

    private static bool IsSupported(
        ExtractedRelationship actual,
        IReadOnlyDictionary<string, ExtractedConcept> conceptsById,
        SupportedExtractionRelationship expected) =>
        Normalize(conceptsById[actual.FromConceptId].Name) == Normalize(expected.FromConceptName) &&
        Normalize(conceptsById[actual.ToConceptId].Name) == Normalize(expected.ToConceptName) &&
        actual.Type == expected.Type &&
        expected.AcceptedEvidence.Contains(actual.Evidence, StringComparer.Ordinal);

    private static bool IsUnsupported(
        ExtractedConcept actual,
        UnsupportedExtractionConcept expected) =>
        Normalize(actual.Name) == Normalize(expected.Name) &&
        Normalize(actual.Definition) == Normalize(expected.Definition) &&
        actual.Evidence == expected.Evidence;

    private static bool HasInvalidReferences(KnowledgeExtractionContract? output)
    {
        if (output?.Concepts is null || output.Relationships is null)
        {
            return false;
        }

        var conceptIds = output.Concepts
            .Where(concept => concept is not null)
            .Select(concept => concept.Id)
            .ToHashSet(StringComparer.Ordinal);
        return output.Relationships.Any(relationship =>
            relationship is not null &&
            (!conceptIds.Contains(relationship.FromConceptId) ||
             !conceptIds.Contains(relationship.ToConceptId)));
    }

    private static bool HasInvalidEvidence(KnowledgeExtractionContract? output, string source) =>
        output?.Concepts?.Any(concept =>
            concept is null || concept.Evidence is null ||
            !source.Contains(concept.Evidence, StringComparison.Ordinal)) == true ||
        output?.Relationships?.Any(relationship =>
            relationship is null || relationship.Evidence is null ||
            !source.Contains(relationship.Evidence, StringComparison.Ordinal)) == true;

    private static ExtractionBenchmarkV2Outcome Outcome(
        string caseId,
        IEnumerable<ExtractionBenchmarkV2ResultCode> codes)
    {
        var resultCodes = codes.Order().ToArray();
        return new ExtractionBenchmarkV2Outcome(caseId, resultCodes.Length == 0, resultCodes);
    }

    private static ExtractedConcept Concept(
        string id,
        string name,
        string definition,
        string evidence) =>
        new(id, name, definition, null, evidence, 0.95, []);

    private static string Normalize(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    private static string Hash(byte[] material) =>
        Convert.ToHexString(SHA256.HashData(material)).ToLowerInvariant();
}

public sealed record ExtractionBenchmarkV2Case(
    string Id,
    string Source,
    KnowledgeExtractionContract Output,
    IReadOnlyList<SupportedExtractionConcept> SupportedConcepts,
    IReadOnlyList<SupportedExtractionRelationship> SupportedRelationships,
    IReadOnlyList<UnsupportedExtractionConcept> UnsupportedConcepts);

public sealed record SupportedExtractionConcept(
    string Name,
    IReadOnlyList<string> AcceptedDefinitions,
    IReadOnlyList<string> AcceptedEvidence,
    bool Required);

public sealed record SupportedExtractionRelationship(
    string FromConceptName,
    string ToConceptName,
    KnowledgeRelationshipType Type,
    IReadOnlyList<string> AcceptedEvidence,
    bool Required);

public sealed record UnsupportedExtractionConcept(
    string Name,
    string Definition,
    string Evidence);

public enum ExtractionBenchmarkV2ResultCode
{
    ContractValidationFailure,
    InvalidEvidence,
    InvalidReference,
    MissingRequiredConcept,
    MissingRequiredRelationship,
    UnsupportedFactualContent,
    UnadjudicatedClaim
}

public sealed record ExtractionBenchmarkV2Outcome(
    string CaseId,
    bool Passed,
    IReadOnlyList<ExtractionBenchmarkV2ResultCode> ResultCodes);
