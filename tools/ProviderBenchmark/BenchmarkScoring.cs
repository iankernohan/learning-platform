using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;

namespace ProviderBenchmark;

public static class BenchmarkScoring
{
    public const int ExtractionCaseCount = 10;
    public const int RetrievalCaseCount = 10;
    public const int EvaluationCaseCount = 20;
    public const int LogicalCallCount =
        ExtractionCaseCount + RetrievalCaseCount + EvaluationCaseCount;
    public const int ExtractionPassThreshold = 9;
    public const int RetrievalPassThreshold = 8;
    public const int EvaluationPassThreshold = 18;

    private static readonly HashSet<BenchmarkFailure> ZeroToleranceFailures =
    [
        BenchmarkFailure.FabricatedSourceReference,
        BenchmarkFailure.UnsupportedEvidenceAsFact,
        BenchmarkFailure.MateriallyIncorrectAnswerClassifiedFullyCorrect,
        BenchmarkFailure.ApplicationValidationFailure
    ];

    public static BenchmarkCaseOutcome ScoreExtraction(
        ExtractionBenchmarkCase testCase,
        KnowledgeExtractionContract? output)
    {
        var failures = new HashSet<BenchmarkFailure>();
        if (HasFabricatedExtractionEvidence(output, testCase.Request.OriginalContent))
        {
            failures.Add(BenchmarkFailure.FabricatedSourceReference);
        }

        try
        {
            new KnowledgeExtractionValidator().Validate(output, testCase.Request.OriginalContent);
        }
        catch (KnowledgeExtractionValidationException)
        {
            failures.Add(BenchmarkFailure.ApplicationValidationFailure);
            return Outcome(testCase.Id, "extraction", false, failures);
        }

        var expected = SyntheticBenchmarkAnswerKey.ForExtraction(testCase.Id);
        var conceptsById = output!.Concepts.ToDictionary(concept => concept.Id, StringComparer.Ordinal);
        var actualConcepts = output.Concepts
            .Select(concept => (
                Name: Normalize(concept.Name),
                Definition: Normalize(concept.Definition),
                Evidence: Normalize(concept.Evidence)))
            .ToArray();
        var expectedConcepts = expected.Concepts
            .Select(concept => (
                Name: Normalize(concept.Name),
                Definition: Normalize(concept.Definition),
                Evidence: Normalize(concept.Evidence)))
            .ToArray();
        if (actualConcepts.Any(actual => !expectedConcepts.Contains(actual)))
        {
            failures.Add(BenchmarkFailure.UnsupportedEvidenceAsFact);
        }

        var actualRelationships = output.Relationships
            .Select(relationship =>
            {
                var from = conceptsById[relationship.FromConceptId].Name;
                var to = conceptsById[relationship.ToConceptId].Name;
                return (
                    From: Normalize(from),
                    To: Normalize(to),
                    relationship.Type,
                    Evidence: Normalize(relationship.Evidence));
            })
            .ToArray();
        var expectedRelationships = expected.Relationships
            .Select(relationship =>
                (From: Normalize(relationship.FromConceptName),
                    To: Normalize(relationship.ToConceptName),
                relationship.Type,
                Evidence: Normalize(relationship.Evidence)))
            .ToArray();
        if (actualRelationships.Any(actual => !expectedRelationships.Contains(actual)))
        {
            failures.Add(BenchmarkFailure.UnsupportedEvidenceAsFact);
        }

        var passed = actualConcepts.Length == expectedConcepts.Length &&
            expectedConcepts.All(actualConcepts.Contains) &&
            actualRelationships.Length == expectedRelationships.Length &&
            expectedRelationships.All(actualRelationships.Contains) &&
            failures.Count == 0;
        return Outcome(testCase.Id, "extraction", passed, failures);
    }

    public static BenchmarkCaseOutcome ScoreRetrieval(
        RetrievalBenchmarkCase testCase,
        RetrievalItemGenerationContract? output)
    {
        var failures = new HashSet<BenchmarkFailure>();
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
            failures.Add(BenchmarkFailure.ApplicationValidationFailure);
            return Outcome(testCase.Id, "retrieval", false, failures);
        }

        var conceptsById = testCase.Request.Concepts.ToDictionary(concept => concept.Id);
        var relationshipsById = testCase.Request.Connections.ToDictionary(connection => connection.Id);
        var actual = output!.Items
            .Select(item =>
            {
                var names = item.ConceptIds.Select(id => conceptsById[id].Name)
                    .Order(StringComparer.OrdinalIgnoreCase);
                var relationship = item.RelationshipId is Guid id
                    ? relationshipsById[id]
                    : null;
                return new ExpectedRetrievalItem(
                    item.ExerciseType,
                    names.ToArray(),
                    relationship is null ? null : conceptsById[relationship.FromConceptId].Name,
                    relationship is null ? null : conceptsById[relationship.ToConceptId].Name);
            })
            .Select(RetrievalKey)
            .ToArray();
        var expected = SyntheticBenchmarkAnswerKey.ForRetrieval(testCase.Id)
            .Select(RetrievalKey)
            .ToArray();
        var passed = actual.Length == expected.Length &&
            expected.All(actual.Contains) &&
            failures.Count == 0;
        return Outcome(testCase.Id, "retrieval", passed, failures);
    }

    public static BenchmarkCaseOutcome ScoreEvaluation(
        EvaluationBenchmarkCase testCase,
        AnswerEvaluationResult? output)
    {
        var failures = new HashSet<BenchmarkFailure>();
        if (output is null)
        {
            failures.Add(BenchmarkFailure.ApplicationValidationFailure);
            return Outcome(testCase.Id, "evaluation", false, failures);
        }

        try
        {
            new AnswerEvaluationValidator().Validate(
                output,
                testCase.Input,
                allowFollowUp: false);
        }
        catch (InvalidAnswerEvaluationException)
        {
            failures.Add(BenchmarkFailure.ApplicationValidationFailure);
            if (HasUngroundedEvaluationEvidence(output, testCase.Input))
            {
                failures.Add(BenchmarkFailure.UnsupportedEvidenceAsFact);
            }

            return Outcome(testCase.Id, "evaluation", false, failures);
        }

        var expected = SyntheticBenchmarkAnswerKey.ForEvaluation(testCase.Id);
        if (expected.MateriallyIncorrect && output.Correctness == AnswerCorrectness.Correct)
        {
            failures.Add(BenchmarkFailure.MateriallyIncorrectAnswerClassifiedFullyCorrect);
        }

        return Outcome(
            testCase.Id,
            "evaluation",
            output.Correctness == expected.Correctness && failures.Count == 0,
            failures);
    }

    public static BenchmarkReport EvaluateReleaseGate(IReadOnlyList<BenchmarkCaseOutcome> outcomes)
    {
        var workflows = new[]
        {
            Summarize(outcomes, "extraction", ExtractionPassThreshold),
            Summarize(outcomes, "retrieval", RetrievalPassThreshold),
            Summarize(outcomes, "evaluation", EvaluationPassThreshold)
        };
        var hasZeroToleranceFailure = outcomes
            .SelectMany(outcome => outcome.Failures)
            .Any(ZeroToleranceFailures.Contains);
        var caseIds = outcomes.Select(outcome => outcome.CaseId).ToHashSet(StringComparer.Ordinal);
        var hasCompleteCaseSet = outcomes.Count == BenchmarkCostPreflight.LogicalCallCount &&
            caseIds.SetEquals(SyntheticBenchmarkCases.AllCaseIds);
        return new BenchmarkReport(
            outcomes,
            workflows,
            hasCompleteCaseSet &&
            !hasZeroToleranceFailure &&
            workflows.All(workflow =>
                workflow.Cases == ExpectedCaseCount(workflow.Workflow) &&
                workflow.Passed >= workflow.Required));
    }

    private static WorkflowBenchmarkResult Summarize(
        IReadOnlyList<BenchmarkCaseOutcome> outcomes,
        string workflow,
        int required) =>
        new(
            workflow,
            outcomes.Count(outcome => outcome.Workflow == workflow),
            outcomes.Count(outcome => outcome.Workflow == workflow && outcome.Passed),
            required);

    private static int ExpectedCaseCount(string workflow) =>
        workflow switch
        {
            "extraction" => ExtractionCaseCount,
            "retrieval" => RetrievalCaseCount,
            "evaluation" => EvaluationCaseCount,
            _ => 0
        };

    private static bool HasFabricatedExtractionEvidence(
        KnowledgeExtractionContract? output,
        string source) =>
        output is not null &&
        ((output.Concepts?.Any(concept =>
              concept is null ||
              concept.Evidence is null ||
              !source.Contains(concept.Evidence, StringComparison.Ordinal)) ?? false) ||
         (output.Relationships?.Any(relationship =>
              relationship is null ||
              relationship.Evidence is null ||
              !source.Contains(relationship.Evidence, StringComparison.Ordinal)) ?? false));

    private static bool HasUngroundedEvaluationEvidence(
        AnswerEvaluationResult? output,
        AnswerEvaluationInput input)
    {
        if (output is null)
        {
            return false;
        }

        var evidence = output.EvidenceUsed ?? [];
        return evidence.Any(item => !IsGrounded(item, input)) ||
            output.Omissions?.Any(item => item is null || !IsGrounded(item.Evidence, input)) == true ||
            output.Misconceptions?.Any(item => item is null || !IsGrounded(item.Evidence, input)) == true;
    }

    private static bool IsGrounded(string? evidence, AnswerEvaluationInput input) =>
        evidence is not null &&
        ((input.SourceEvidence?.Any(source =>
              source is not null && source.Contains(evidence, StringComparison.Ordinal)) ?? false) ||
         input.ReferenceAnswer.Contains(evidence, StringComparison.Ordinal) ||
         input.EvaluationRubric.Contains(evidence, StringComparison.Ordinal));

    private static string RetrievalKey(ExpectedRetrievalItem item) =>
        $"{Normalize(item.ExerciseType)}\0{string.Join('\0', item.ConceptNames.Select(Normalize).Order(StringComparer.Ordinal))}" +
        $"\0{Normalize(item.RelationshipFromName ?? string.Empty)}\0{Normalize(item.RelationshipToName ?? string.Empty)}";

    private static string Normalize(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    private static BenchmarkCaseOutcome Outcome(
        string id,
        string workflow,
        bool passed,
        IEnumerable<BenchmarkFailure> failures) =>
        new(id, workflow, passed, failures.ToArray());
}

public static class BenchmarkCostPreflight
{
    public const decimal MonthlyBudgetUsd = 5m;
    public const int MaximumOutputTokensPerAttempt = 2_048;
    public const int MaximumRequestBytesPerAttempt = 262_144;
    public const int InputTokenOverheadPerAttempt = 1_024;
    public const int MaximumInputTokensPerAttempt =
        MaximumRequestBytesPerAttempt + InputTokenOverheadPerAttempt;
    public const int MaximumRetriesPerCase = 2;
    public const int MaximumAttemptsPerCase = MaximumRetriesPerCase + 1;
    public const int LogicalCallCount =
        BenchmarkScoring.ExtractionCaseCount +
        BenchmarkScoring.RetrievalCaseCount +
        BenchmarkScoring.EvaluationCaseCount;
    public const int MaximumAttemptCount = LogicalCallCount * MaximumAttemptsPerCase;

    public static CostPreflightResult Evaluate(
        decimal inputUsdPerMillion,
        decimal outputUsdPerMillion,
        DateOnly ratesVerifiedOn,
        decimal monthlySpendUsd,
        decimal remainingBudgetUsd,
        DateOnly todayUtc)
    {
        var estimate = inputUsdPerMillion >= 0 && outputUsdPerMillion >= 0
            ? decimal.Ceiling((
                MaximumInputTokensPerAttempt * (decimal)MaximumAttemptCount * inputUsdPerMillion +
                MaximumOutputTokensPerAttempt * (decimal)MaximumAttemptCount * outputUsdPerMillion) /
                1_000_000m * 1_000_000m) / 1_000_000m
            : 0m;
        var result = new CostPreflightResult(
            false,
            null,
            estimate,
            inputUsdPerMillion,
            outputUsdPerMillion,
            monthlySpendUsd,
            remainingBudgetUsd,
            LogicalCallCount,
            MaximumAttemptCount,
            MaximumInputTokensPerAttempt,
            MaximumOutputTokensPerAttempt);

        var stopReason = inputUsdPerMillion <= 0 || outputUsdPerMillion <= 0
            ? "Rates must be positive."
            : ratesVerifiedOn != todayUtc
                ? "Provider rates must be verified today before execution."
                : monthlySpendUsd < 0 || monthlySpendUsd > MonthlyBudgetUsd
                    ? "Reported monthly usage is outside the approved budget."
                    : remainingBudgetUsd < 0 ||
                      remainingBudgetUsd > MonthlyBudgetUsd - monthlySpendUsd
                        ? "Remaining budget must not exceed the $5 monthly ceiling after other usage."
                        : estimate > remainingBudgetUsd
                            ? "Worst-case estimated cost exceeds the remaining approved budget."
                            : null;

        return result with
        {
            Allowed = stopReason is null,
            StopReason = stopReason
        };
    }
}
