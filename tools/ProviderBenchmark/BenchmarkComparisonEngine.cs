namespace ProviderBenchmark;

public enum BenchmarkPairedCaseStatus
{
    LeftOnlyPass,
    BothPass,
    BothFail,
    RightOnlyPass,
    IncompleteMissing
}

public sealed record BenchmarkComparisonOptions(
    int? PlannedRepeats = null,
    double? ExtractionImprovementMargin = null,
    double? RetrievalNonInferiorityMargin = null,
    double? EvaluationNonInferiorityMargin = null,
    IReadOnlyList<BenchmarkRateCard>? RateCards = null,
    int CostRoundingDecimals = BenchmarkCostEstimator.DefaultRoundingDecimals,
    ulong BootstrapSeed = 0x94_2026_1128UL,
    int BootstrapIterations = 2_000,
    TimeProvider? TimeProvider = null,
    BenchmarkProviderSelection? ExpectedLeftProvider = null,
    BenchmarkProviderSelection? ExpectedRightProvider = null);

public sealed record BenchmarkProviderParticipantSummary(
    string ProviderIdentifier,
    string RequestedModel,
    string SchemaEnvelopeMode,
    IReadOnlyList<string> ReturnedModels,
    IReadOnlyList<string> ModelSnapshots,
    string SnapshotStatus,
    IReadOnlyList<string> SourceRevisions,
    int RunCount);

public sealed record BenchmarkSettingDifference(
    string SettingName,
    string LeftValue,
    string RightValue,
    string Classification);

public sealed record BenchmarkWorkflowSchemaDifference(
    string Workflow,
    string SchemaName,
    string SchemaVersion,
    string CanonicalSchemaHash,
    string LeftSchemaEnvelopeMode,
    string RightSchemaEnvelopeMode,
    string LeftProviderSchemaHash,
    string RightProviderSchemaHash,
    bool ProviderSchemasIdentical,
    int LeftStrippedConstraintCount,
    int RightStrippedConstraintCount,
    IReadOnlyList<AnthropicStrippedConstraint> LeftStrippedConstraints,
    IReadOnlyList<AnthropicStrippedConstraint> RightStrippedConstraints,
    string AuthoritativeLocalValidator);

public sealed record BenchmarkEnvelopeAndParitySummary(
    bool IsMatchedCorpusAndScorer,
    string ComparisonClassification,
    IReadOnlyList<string> ParityMismatches,
    IReadOnlyList<BenchmarkSettingDifference> SettingDifferences,
    IReadOnlyList<BenchmarkWorkflowSchemaDifference> WorkflowSchemaDifferences,
    IReadOnlyList<string> MissingOrUnknownMetadata);

public sealed record BenchmarkPairedCaseOutcome(
    int RepeatIndex,
    string CaseId,
    string Workflow,
    string Arm,
    BenchmarkCaseExecutionStatus LeftStatus,
    BenchmarkCaseExecutionStatus RightStatus,
    BenchmarkPairedCaseStatus PairStatus,
    int? PassDifference,
    IReadOnlyList<BenchmarkFailureClassification> LeftFailureClassifications,
    IReadOnlyList<BenchmarkFailureClassification> RightFailureClassifications,
    IReadOnlyList<BenchmarkV2ResultCode> LeftV2ResultCodes,
    IReadOnlyList<BenchmarkV2ResultCode> RightV2ResultCodes,
    int LeftAttempts,
    int RightAttempts,
    int LeftRetries,
    int RightRetries,
    double? LeftTotalLatencyMs,
    double? RightTotalLatencyMs,
    double? LatencyDifferenceMs,
    BenchmarkAggregatedTokenUsage LeftUsage,
    BenchmarkAggregatedTokenUsage RightUsage);

public sealed record BenchmarkWinTieLossSummary(
    int LeftWins,
    int Ties,
    int BothPass,
    int BothFail,
    int RightWins);

public sealed record BenchmarkCaseRepeatMean(
    string CaseId,
    int CompleteRepeats,
    int MissingRepeats,
    double? MeanPassDifference);

public sealed record BenchmarkRepeatIntervalSummary(
    int RepeatIndex,
    int PlannedPairs,
    int CompletePairs,
    int MissingPairs,
    int LeftWins,
    int Ties,
    int RightWins,
    double? PointDifference,
    double? ConservativeLower95,
    double? ConservativeUpper95,
    double WorstCaseMissingConservativeLower95);

public sealed record BenchmarkBootstrapInterval(
    double Lower95,
    double Upper95,
    int CaseClusterCount,
    int Iterations,
    ulong Seed,
    bool IsDescriptiveSmallSample);

public sealed record BenchmarkWorkflowStatisticalSummary(
    int PlannedCases,
    int PlannedRepeats,
    int CasesWithCompleteRepeats,
    int PlannedPairs,
    int CompletePairs,
    int MissingPairs,
    int MissingLeftPairs,
    int MissingRightPairs,
    int MissingBothPairs,
    double? CaseWeightedMeanDifference,
    double WorstCaseMissingLowerBound,
    double WorstCaseMissingUpperBound,
    IReadOnlyList<BenchmarkCaseRepeatMean> CaseMeans,
    IReadOnlyList<BenchmarkRepeatIntervalSummary> PerRepeatIntervals,
    BenchmarkBootstrapInterval? CaseClusterBootstrap95,
    double? PreRegisteredThreshold,
    string ScreeningDecision);

public sealed record BenchmarkWorkflowSideAggregate(
    int PlannedCases,
    int ExecutedCases,
    int MissingCases,
    int CompletedWithoutProviderFailureCount,
    int PassedCases,
    int FailedCases,
    double? PassRateOverExecuted,
    double? PassRateOverPlanned,
    int TotalAttempts,
    int TotalRetries,
    int CasesSucceededAfterRetry,
    int CasesFailedAfterRetries,
    int ValidationFailureCount,
    int ResponseDecodeFailureCount,
    int ProvenanceFailureCount,
    int ProviderFailureCount,
    int RefusalFailureCount,
    int TimeoutFailureCount,
    int ScorerFailureCount,
    int RubricOrAdjudicationFailureCount,
    BenchmarkLatencyDistribution CaseLatency,
    BenchmarkLatencyDistribution AttemptLatency,
    BenchmarkAggregatedTokenUsage Usage);

public sealed record BenchmarkWorkflowComparison(
    string Workflow,
    string Arm,
    BenchmarkWorkflowSideAggregate Left,
    BenchmarkWorkflowSideAggregate Right,
    BenchmarkWinTieLossSummary WinTieLoss,
    BenchmarkWorkflowStatisticalSummary Statistics,
    IReadOnlyList<BenchmarkPairedCaseOutcome> PairedCases);

public sealed record BenchmarkArmComparison(
    string Arm,
    int PlannedRepeats,
    string ArmScreeningStatus,
    IReadOnlyList<BenchmarkWorkflowComparison> Workflows);

public sealed record BenchmarkWithinProviderArmContrast(
    string ProviderIdentifier,
    string RequestedModel,
    string CandidateArm,
    string BaselineArm,
    string Workflow,
    bool IsExploratoryWithinProviderContrast,
    bool InputsIdenticalBetweenArms,
    int PlannedPairs,
    int CompletePairs,
    int MissingPairs,
    BenchmarkWinTieLossSummary WinTieLoss,
    double? CaseWeightedMeanDifference,
    double WorstCaseMissingLowerBound,
    double WorstCaseMissingUpperBound);

public sealed record BenchmarkComparisonEstimatedCosts(
    string EstimateVersion,
    string CostBasis,
    bool IsEstimated,
    bool IsBilledCost,
    BenchmarkProviderCostSummary Left,
    BenchmarkProviderCostSummary Right);

public sealed record BenchmarkComparisonReport(
    string ComparisonVersion,
    string ProtocolVersion,
    string BenchmarkVersion,
    DateTimeOffset GeneratedAtUtc,
    BenchmarkProviderParticipantSummary LeftProvider,
    BenchmarkProviderParticipantSummary RightProvider,
    BenchmarkEnvelopeAndParitySummary EnvelopeAndParity,
    IReadOnlyList<BenchmarkArmComparison> Arms,
    IReadOnlyList<BenchmarkWithinProviderArmContrast> ExploratoryWithinProviderContrasts,
    BenchmarkComparisonEstimatedCosts? EstimatedCosts);

public static class BenchmarkComparisonEngine
{
    public const string ProtocolVersion = "luna-haiku-comparison-v1";

    private static readonly string[] CanonicalArmOrder =
    [
        BenchmarkFingerprintCalculator.BaselineArm,
        LunaContextExperimentHandler.InstructionsVersion,
        LunaContextExperimentHandler.ReducedContextVersion
    ];

    private static readonly string[] CanonicalWorkflowOrder =
    [
        "extraction",
        "retrieval",
        "evaluation"
    ];

    public static BenchmarkComparisonReport Compare(
        BenchmarkRunTelemetry leftRun,
        BenchmarkRunTelemetry rightRun,
        BenchmarkComparisonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(leftRun);
        ArgumentNullException.ThrowIfNull(rightRun);
        return Compare([leftRun], [rightRun], options);
    }

    public static BenchmarkComparisonReport Compare(
        IReadOnlyList<BenchmarkRunTelemetry> leftRuns,
        IReadOnlyList<BenchmarkRunTelemetry> rightRuns,
        BenchmarkComparisonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(leftRuns);
        ArgumentNullException.ThrowIfNull(rightRuns);
        if (leftRuns.Count == 0 && rightRuns.Count == 0)
        {
            throw new ArgumentException("At least one benchmark telemetry run is required.");
        }

        var effectiveOptions = options ?? new BenchmarkComparisonOptions();
        ValidateMargins(effectiveOptions);

        var timeProvider = effectiveOptions.TimeProvider ?? TimeProvider.System;
        var benchmarkVersion = leftRuns.FirstOrDefault()?.BenchmarkVersion
            ?? rightRuns.First().BenchmarkVersion;

        var leftFallbackProvider = effectiveOptions.ExpectedLeftProvider ?? BenchmarkProviderSelection.Default;
        var rightFallbackProvider = effectiveOptions.ExpectedRightProvider ?? BenchmarkProviderSelection.AnthropicHaiku55;
        var leftAnchor = leftRuns.FirstOrDefault()?.ProviderEnvelope
            ?? BenchmarkFingerprintCalculator.CreateProviderEnvelope(leftFallbackProvider, LunaExperimentArm.None);
        var rightAnchor = rightRuns.FirstOrDefault()?.ProviderEnvelope
            ?? BenchmarkFingerprintCalculator.CreateProviderEnvelope(rightFallbackProvider, LunaExperimentArm.None);

        var leftParticipant = BuildParticipantSummary(leftRuns, leftAnchor);
        var rightParticipant = BuildParticipantSummary(rightRuns, rightAnchor);

        var maxObservedRepeat = leftRuns.Concat(rightRuns)
            .Select(r => Math.Max(1, r.RepeatIndex))
            .DefaultIfEmpty(1)
            .Max();
        var plannedRepeats = Math.Max(effectiveOptions.PlannedRepeats ?? maxObservedRepeat, maxObservedRepeat);

        var presentArms = CanonicalArmOrder
            .Where(arm => leftRuns.Any(r => r.Arm == arm) || rightRuns.Any(r => r.Arm == arm))
            .ToList();
        foreach (var extraArm in leftRuns.Concat(rightRuns)
                     .Select(r => r.Arm)
                     .Distinct(StringComparer.Ordinal)
                     .Where(arm => !presentArms.Contains(arm, StringComparer.Ordinal)))
        {
            presentArms.Add(extraArm);
        }

        var presentWorkflows = CanonicalWorkflowOrder
            .Where(wf =>
                leftRuns.Any(r => r.Workflows.Any(w => w.Workflow == wf)) ||
                rightRuns.Any(r => r.Workflows.Any(w => w.Workflow == wf)))
            .ToArray();
        if (presentWorkflows.Length == 0)
        {
            presentWorkflows = CanonicalWorkflowOrder;
        }

        var envelopeAndParity = BuildEnvelopeAndParitySummary(
            leftRuns,
            rightRuns,
            leftAnchor,
            rightAnchor,
            leftParticipant,
            rightParticipant,
            presentWorkflows);

        var armComparisons = new List<BenchmarkArmComparison>(presentArms.Count);
        foreach (var arm in presentArms)
        {
            var leftArmRuns = leftRuns.Where(r => r.Arm == arm).ToArray();
            var rightArmRuns = rightRuns.Where(r => r.Arm == arm).ToArray();

            var wfComparisons = presentWorkflows
                .Select(wf => BuildWorkflowComparison(
                    benchmarkVersion,
                    wf,
                    arm,
                    plannedRepeats,
                    leftArmRuns,
                    rightArmRuns,
                    envelopeAndParity.IsMatchedCorpusAndScorer,
                    effectiveOptions))
                .ToArray();

            var allThreePresent = CanonicalWorkflowOrder.All(wf =>
                wfComparisons.Any(c => c.Workflow == wf));
            var allCleared = allThreePresent &&
                wfComparisons.All(c => c.Statistics.ScreeningDecision == "meets_screening_criterion");

            var armStatus = !envelopeAndParity.IsMatchedCorpusAndScorer
                ? "inconclusive_unmatched_runs"
                : !HasAllPreRegisteredMargins(effectiveOptions)
                    ? "inconclusive_margins_not_preregistered"
                    : allCleared
                        ? "meets_all_preregistered_screening_criteria"
                        : "inconclusive";

            armComparisons.Add(new BenchmarkArmComparison(
                Arm: arm,
                PlannedRepeats: plannedRepeats,
                ArmScreeningStatus: armStatus,
                Workflows: wfComparisons));
        }

        var exploratoryContrasts = new List<BenchmarkWithinProviderArmContrast>();
        exploratoryContrasts.AddRange(BuildWithinProviderContrasts(
            leftRuns, leftAnchor, benchmarkVersion, presentWorkflows, plannedRepeats));
        exploratoryContrasts.AddRange(BuildWithinProviderContrasts(
            rightRuns, rightAnchor, benchmarkVersion, presentWorkflows, plannedRepeats));

        BenchmarkComparisonEstimatedCosts? estimatedCosts = null;
        if (effectiveOptions.RateCards is { Count: > 0 } rateCards)
        {
            foreach (var card in rateCards)
            {
                card.Validate();
            }

            var leftCard = rateCards.FirstOrDefault(c =>
                string.Equals(c.ProviderIdentifier, leftAnchor.ProviderIdentifier, StringComparison.Ordinal) &&
                string.Equals(c.ModelIdentifier, leftAnchor.RequestedModel, StringComparison.Ordinal));
            var rightCard = rateCards.FirstOrDefault(c =>
                string.Equals(c.ProviderIdentifier, rightAnchor.ProviderIdentifier, StringComparison.Ordinal) &&
                string.Equals(c.ModelIdentifier, rightAnchor.RequestedModel, StringComparison.Ordinal));

            var leftCost = BenchmarkCostEstimator.EstimateProviderRuns(
                leftRuns,
                leftAnchor.ProviderIdentifier,
                leftAnchor.RequestedModel,
                leftCard,
                effectiveOptions.CostRoundingDecimals);
            var rightCost = BenchmarkCostEstimator.EstimateProviderRuns(
                rightRuns,
                rightAnchor.ProviderIdentifier,
                rightAnchor.RequestedModel,
                rightCard,
                effectiveOptions.CostRoundingDecimals);

            estimatedCosts = new BenchmarkComparisonEstimatedCosts(
                EstimateVersion: BenchmarkTelemetryVersions.CostEstimateVersion,
                CostBasis: BenchmarkCostEstimator.CostBasisLabel,
                IsEstimated: true,
                IsBilledCost: false,
                Left: leftCost,
                Right: rightCost);
        }

        return new BenchmarkComparisonReport(
            ComparisonVersion: BenchmarkTelemetryVersions.ComparisonVersion,
            ProtocolVersion: ProtocolVersion,
            BenchmarkVersion: benchmarkVersion,
            GeneratedAtUtc: timeProvider.GetUtcNow(),
            LeftProvider: leftParticipant,
            RightProvider: rightParticipant,
            EnvelopeAndParity: envelopeAndParity,
            Arms: armComparisons,
            ExploratoryWithinProviderContrasts: exploratoryContrasts,
            EstimatedCosts: estimatedCosts);
    }

    public static (double Lower, double Upper) ComputeClopperPearsonInterval(
        int successes,
        int trials,
        double twoSidedAlpha = 0.025)
    {
        if (trials <= 0 || successes < 0 || successes > trials)
        {
            throw new ArgumentOutOfRangeException(nameof(successes));
        }

        if (twoSidedAlpha is <= 0 or >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(twoSidedAlpha));
        }

        var tail = twoSidedAlpha / 2.0;
        var logFact = BuildLogFactorials(trials);

        double lower = 0.0;
        if (successes > 0)
        {
            double lo = 0.0, hi = 1.0;
            for (var iter = 0; iter < 64; iter++)
            {
                var mid = 0.5 * (lo + hi);
                var upperTailProb = BinomialUpperTail(successes, trials, mid, logFact);
                if (upperTailProb < tail)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            lower = 0.5 * (lo + hi);
        }

        double upper = 1.0;
        if (successes < trials)
        {
            double lo = 0.0, hi = 1.0;
            for (var iter = 0; iter < 64; iter++)
            {
                var mid = 0.5 * (lo + hi);
                var lowerTailProb = BinomialLowerTail(successes, trials, mid, logFact);
                if (lowerTailProb > tail)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            upper = 0.5 * (lo + hi);
        }

        return (lower, upper);
    }

    public static (double Lower95, double Upper95) ComputeConservativePairedDifferenceInterval(
        int leftOnlyPasses,
        int rightOnlyPasses,
        int totalPairs)
    {
        if (totalPairs <= 0 || leftOnlyPasses < 0 || rightOnlyPasses < 0 || leftOnlyPasses + rightOnlyPasses > totalPairs)
        {
            throw new ArgumentOutOfRangeException(nameof(totalPairs));
        }

        var (winLow, winHigh) = ComputeClopperPearsonInterval(leftOnlyPasses, totalPairs, twoSidedAlpha: 0.025);
        var (lossLow, lossHigh) = ComputeClopperPearsonInterval(rightOnlyPasses, totalPairs, twoSidedAlpha: 0.025);

        var lower = Math.Clamp(winLow - lossHigh, -1.0, 1.0);
        var upper = Math.Clamp(winHigh - lossLow, -1.0, 1.0);
        return (
            Math.Round(lower, 6, MidpointRounding.AwayFromZero),
            Math.Round(upper, 6, MidpointRounding.AwayFromZero));
    }

    private static BenchmarkWorkflowComparison BuildWorkflowComparison(
        string benchmarkVersion,
        string workflow,
        string arm,
        int plannedRepeats,
        IReadOnlyList<BenchmarkRunTelemetry> leftArmRuns,
        IReadOnlyList<BenchmarkRunTelemetry> rightArmRuns,
        bool isMatchedCorpusAndScorer,
        BenchmarkComparisonOptions options)
    {
        var plannedCaseIds = BenchmarkFingerprintCalculator.GetPlannedCaseIds(benchmarkVersion, workflow);
        var leftByRepeatAndCase = IndexCasesByRepeatAndCase(leftArmRuns, workflow);
        var rightByRepeatAndCase = IndexCasesByRepeatAndCase(rightArmRuns, workflow);

        var pairedOutcomes = new List<BenchmarkPairedCaseOutcome>(plannedCaseIds.Count * plannedRepeats);
        var allLeftCases = new List<BenchmarkCaseTelemetry>(plannedCaseIds.Count * plannedRepeats);
        var allRightCases = new List<BenchmarkCaseTelemetry>(plannedCaseIds.Count * plannedRepeats);

        for (var repeat = 1; repeat <= plannedRepeats; repeat++)
        {
            foreach (var caseId in plannedCaseIds)
            {
                var leftCase = leftByRepeatAndCase.GetValueOrDefault((repeat, caseId))
                    ?? CreateMissingPlaceholderCase(caseId, workflow, arm, repeat);
                var rightCase = rightByRepeatAndCase.GetValueOrDefault((repeat, caseId))
                    ?? CreateMissingPlaceholderCase(caseId, workflow, arm, repeat);

                allLeftCases.Add(leftCase);
                allRightCases.Add(rightCase);

                var (pairStatus, passDiff) = ClassifyPair(leftCase.Status, rightCase.Status);
                double? latencyDiff = leftCase.TotalLatencyMs.HasValue && rightCase.TotalLatencyMs.HasValue
                    ? Math.Round(leftCase.TotalLatencyMs.Value - rightCase.TotalLatencyMs.Value, 3, MidpointRounding.AwayFromZero)
                    : null;

                pairedOutcomes.Add(new BenchmarkPairedCaseOutcome(
                    RepeatIndex: repeat,
                    CaseId: caseId,
                    Workflow: workflow,
                    Arm: arm,
                    LeftStatus: leftCase.Status,
                    RightStatus: rightCase.Status,
                    PairStatus: pairStatus,
                    PassDifference: passDiff,
                    LeftFailureClassifications: leftCase.FailureClassifications,
                    RightFailureClassifications: rightCase.FailureClassifications,
                    LeftV2ResultCodes: leftCase.V2ResultCodes,
                    RightV2ResultCodes: rightCase.V2ResultCodes,
                    LeftAttempts: leftCase.AttemptCount,
                    RightAttempts: rightCase.AttemptCount,
                    LeftRetries: leftCase.RetryCount,
                    RightRetries: rightCase.RetryCount,
                    LeftTotalLatencyMs: leftCase.TotalLatencyMs,
                    RightTotalLatencyMs: rightCase.TotalLatencyMs,
                    LatencyDifferenceMs: latencyDiff,
                    LeftUsage: leftCase.Usage,
                    RightUsage: rightCase.Usage));
            }
        }

        var leftSide = BuildSideAggregate(allLeftCases);
        var rightSide = BuildSideAggregate(allRightCases);

        var leftWins = pairedOutcomes.Count(p => p.PairStatus == BenchmarkPairedCaseStatus.LeftOnlyPass);
        var bothPass = pairedOutcomes.Count(p => p.PairStatus == BenchmarkPairedCaseStatus.BothPass);
        var bothFail = pairedOutcomes.Count(p => p.PairStatus == BenchmarkPairedCaseStatus.BothFail);
        var rightWins = pairedOutcomes.Count(p => p.PairStatus == BenchmarkPairedCaseStatus.RightOnlyPass);
        var winTieLoss = new BenchmarkWinTieLossSummary(
            LeftWins: leftWins,
            Ties: bothPass + bothFail,
            BothPass: bothPass,
            BothFail: bothFail,
            RightWins: rightWins);

        var statistics = ComputeWorkflowStatistics(
            workflow,
            plannedCaseIds,
            plannedRepeats,
            pairedOutcomes,
            isMatchedCorpusAndScorer,
            options);

        return new BenchmarkWorkflowComparison(
            Workflow: workflow,
            Arm: arm,
            Left: leftSide,
            Right: rightSide,
            WinTieLoss: winTieLoss,
            Statistics: statistics,
            PairedCases: pairedOutcomes);
    }

    private static BenchmarkWorkflowStatisticalSummary ComputeWorkflowStatistics(
        string workflow,
        IReadOnlyList<string> plannedCaseIds,
        int plannedRepeats,
        IReadOnlyList<BenchmarkPairedCaseOutcome> pairedOutcomes,
        bool isMatchedCorpusAndScorer,
        BenchmarkComparisonOptions options)
    {
        var plannedPairs = plannedCaseIds.Count * plannedRepeats;
        var completePairs = pairedOutcomes.Count(p => p.PassDifference.HasValue);
        var missingPairs = plannedPairs - completePairs;
        var missingLeft = pairedOutcomes.Count(p =>
            p.LeftStatus == BenchmarkCaseExecutionStatus.Missing &&
            p.RightStatus != BenchmarkCaseExecutionStatus.Missing);
        var missingRight = pairedOutcomes.Count(p =>
            p.LeftStatus != BenchmarkCaseExecutionStatus.Missing &&
            p.RightStatus == BenchmarkCaseExecutionStatus.Missing);
        var missingBoth = pairedOutcomes.Count(p =>
            p.LeftStatus == BenchmarkCaseExecutionStatus.Missing &&
            p.RightStatus == BenchmarkCaseExecutionStatus.Missing);

        var caseMeans = new List<BenchmarkCaseRepeatMean>(plannedCaseIds.Count);
        var validCaseMeanValues = new List<double>(plannedCaseIds.Count);
        var worstLowCaseMeans = new List<double>(plannedCaseIds.Count);
        var worstHighCaseMeans = new List<double>(plannedCaseIds.Count);

        foreach (var caseId in plannedCaseIds)
        {
            var casePairs = pairedOutcomes.Where(p => p.CaseId == caseId).ToArray();
            var completeDiffs = casePairs.Where(p => p.PassDifference.HasValue)
                .Select(p => (double)p.PassDifference!.Value)
                .ToArray();
            var missingForCase = casePairs.Length - completeDiffs.Length;

            double? caseMean = completeDiffs.Length == 0
                ? null
                : Math.Round(completeDiffs.Average(), 6, MidpointRounding.AwayFromZero);
            if (completeDiffs.Length > 0)
            {
                validCaseMeanValues.Add(completeDiffs.Average());
            }

            caseMeans.Add(new BenchmarkCaseRepeatMean(
                CaseId: caseId,
                CompleteRepeats: completeDiffs.Length,
                MissingRepeats: missingForCase,
                MeanPassDifference: caseMean));

            worstLowCaseMeans.Add(casePairs.Average(p => (double)(p.PassDifference ?? -1)));
            worstHighCaseMeans.Add(casePairs.Average(p => (double)(p.PassDifference ?? +1)));
        }

        double? primaryEstimate = validCaseMeanValues.Count == 0
            ? null
            : Math.Round(validCaseMeanValues.Average(), 6, MidpointRounding.AwayFromZero);
        var worstLower = plannedCaseIds.Count == 0
            ? -1.0
            : Math.Round(worstLowCaseMeans.Average(), 6, MidpointRounding.AwayFromZero);
        var worstUpper = plannedCaseIds.Count == 0
            ? 1.0
            : Math.Round(worstHighCaseMeans.Average(), 6, MidpointRounding.AwayFromZero);

        var perRepeatIntervals = new List<BenchmarkRepeatIntervalSummary>(plannedRepeats);
        for (var repeat = 1; repeat <= plannedRepeats; repeat++)
        {
            var rPairs = pairedOutcomes.Where(p => p.RepeatIndex == repeat).ToArray();
            var rPlanned = rPairs.Length;
            var rComplete = rPairs.Count(p => p.PassDifference.HasValue);
            var rMissing = rPlanned - rComplete;
            var rWins = rPairs.Count(p => p.PairStatus == BenchmarkPairedCaseStatus.LeftOnlyPass);
            var rTies = rPairs.Count(p => p.PairStatus is BenchmarkPairedCaseStatus.BothPass or BenchmarkPairedCaseStatus.BothFail);
            var rLosses = rPairs.Count(p => p.PairStatus == BenchmarkPairedCaseStatus.RightOnlyPass);

            double? pointDiff = rComplete == 0
                ? null
                : Math.Round((double)(rWins - rLosses) / rComplete, 6, MidpointRounding.AwayFromZero);

            double? exactLow = null;
            double? exactHigh = null;
            if (rMissing == 0 && rPlanned > 0)
            {
                (exactLow, exactHigh) = ComputeConservativePairedDifferenceInterval(rWins, rLosses, rPlanned);
            }

            var worstRepeatConservativeLow = rPlanned > 0
                ? ComputeConservativePairedDifferenceInterval(rWins, rLosses + rMissing, rPlanned).Lower95
                : -1.0;

            perRepeatIntervals.Add(new BenchmarkRepeatIntervalSummary(
                RepeatIndex: repeat,
                PlannedPairs: rPlanned,
                CompletePairs: rComplete,
                MissingPairs: rMissing,
                LeftWins: rWins,
                Ties: rTies,
                RightWins: rLosses,
                PointDifference: pointDiff,
                ConservativeLower95: exactLow,
                ConservativeUpper95: exactHigh,
                WorstCaseMissingConservativeLower95: worstRepeatConservativeLow));
        }

        BenchmarkBootstrapInterval? bootstrap = null;
        if (plannedRepeats > 1 && validCaseMeanValues.Count > 0)
        {
            bootstrap = ComputeCaseClusterBootstrap(
                validCaseMeanValues,
                options.BootstrapIterations,
                options.BootstrapSeed);
        }

        var threshold = GetPreRegisteredThreshold(workflow, options);
        var decision = EvaluateScreeningCriterion(
            isMatchedCorpusAndScorer,
            threshold,
            plannedRepeats,
            missingPairs,
            worstLower,
            perRepeatIntervals,
            bootstrap);

        return new BenchmarkWorkflowStatisticalSummary(
            PlannedCases: plannedCaseIds.Count,
            PlannedRepeats: plannedRepeats,
            CasesWithCompleteRepeats: caseMeans.Count(cm => cm.MissingRepeats == 0 && cm.CompleteRepeats > 0),
            PlannedPairs: plannedPairs,
            CompletePairs: completePairs,
            MissingPairs: missingPairs,
            MissingLeftPairs: missingLeft,
            MissingRightPairs: missingRight,
            MissingBothPairs: missingBoth,
            CaseWeightedMeanDifference: primaryEstimate,
            WorstCaseMissingLowerBound: worstLower,
            WorstCaseMissingUpperBound: worstUpper,
            CaseMeans: caseMeans,
            PerRepeatIntervals: perRepeatIntervals,
            CaseClusterBootstrap95: bootstrap,
            PreRegisteredThreshold: threshold,
            ScreeningDecision: decision);
    }

    private static string EvaluateScreeningCriterion(
        bool isMatchedCorpusAndScorer,
        double? threshold,
        int plannedRepeats,
        int missingPairs,
        double worstCaseLowerBound,
        IReadOnlyList<BenchmarkRepeatIntervalSummary> perRepeatIntervals,
        BenchmarkBootstrapInterval? bootstrap)
    {
        if (!isMatchedCorpusAndScorer)
        {
            return "inconclusive_unmatched_runs";
        }

        if (!threshold.HasValue)
        {
            return "inconclusive_margins_not_preregistered";
        }

        var target = threshold.Value;
        if (worstCaseLowerBound <= target)
        {
            return "inconclusive";
        }

        if (plannedRepeats == 1)
        {
            var single = perRepeatIntervals[0];
            var effectiveLower = missingPairs == 0
                ? single.ConservativeLower95
                : single.WorstCaseMissingConservativeLower95;
            return effectiveLower.HasValue && effectiveLower.Value > target
                ? "meets_screening_criterion"
                : "inconclusive";
        }

        if (bootstrap is null || bootstrap.Lower95 <= target)
        {
            return "inconclusive";
        }

        var allRepeatsClear = perRepeatIntervals.All(r =>
        {
            var lower = r.MissingPairs == 0
                ? r.ConservativeLower95
                : r.WorstCaseMissingConservativeLower95;
            return lower.HasValue && lower.Value > target;
        });

        return allRepeatsClear ? "meets_screening_criterion" : "inconclusive";
    }

    private static BenchmarkBootstrapInterval ComputeCaseClusterBootstrap(
        IReadOnlyList<double> caseMeans,
        int iterations,
        ulong seed)
    {
        var count = caseMeans.Count;
        var reps = Math.Clamp(iterations, 200, 50_000);
        var samples = new double[reps];
        var state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

        for (var i = 0; i < reps; i++)
        {
            double sum = 0;
            for (var c = 0; c < count; c++)
            {
                var idx = (int)(NextSplitMix64(ref state) % (ulong)count);
                sum += caseMeans[idx];
            }

            samples[i] = sum / count;
        }

        Array.Sort(samples);
        var lowPos = 0.025 * (reps - 1);
        var highPos = 0.975 * (reps - 1);
        var low = InterpolateSorted(samples, lowPos);
        var high = InterpolateSorted(samples, highPos);

        return new BenchmarkBootstrapInterval(
            Lower95: Math.Round(low, 6, MidpointRounding.AwayFromZero),
            Upper95: Math.Round(high, 6, MidpointRounding.AwayFromZero),
            CaseClusterCount: count,
            Iterations: reps,
            Seed: seed,
            IsDescriptiveSmallSample: count < 20);
    }

    private static ulong NextSplitMix64(ref ulong state)
    {
        ulong z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static double InterpolateSorted(double[] sorted, double position)
    {
        var lo = (int)Math.Floor(position);
        var hi = (int)Math.Ceiling(position);
        if (lo == hi)
        {
            return sorted[lo];
        }

        return sorted[lo] + (sorted[hi] - sorted[lo]) * (position - lo);
    }

    private static IReadOnlyList<BenchmarkWithinProviderArmContrast> BuildWithinProviderContrasts(
        IReadOnlyList<BenchmarkRunTelemetry> providerRuns,
        BenchmarkProviderEnvelopeDescriptor anchor,
        string benchmarkVersion,
        IReadOnlyList<string> workflows,
        int plannedRepeats)
    {
        var contrasts = new List<BenchmarkWithinProviderArmContrast>();
        var armPairs = new (string Candidate, string Baseline)[]
        {
            (LunaContextExperimentHandler.InstructionsVersion, BenchmarkFingerprintCalculator.BaselineArm),
            (LunaContextExperimentHandler.ReducedContextVersion, LunaContextExperimentHandler.InstructionsVersion)
        };

        foreach (var (candidateArm, baselineArm) in armPairs)
        {
            var candRuns = providerRuns.Where(r => r.Arm == candidateArm).ToArray();
            var baseRuns = providerRuns.Where(r => r.Arm == baselineArm).ToArray();
            if (candRuns.Length == 0 || baseRuns.Length == 0)
            {
                continue;
            }

            foreach (var workflow in workflows)
            {
                var plannedCaseIds = BenchmarkFingerprintCalculator.GetPlannedCaseIds(benchmarkVersion, workflow);
                var candCases = IndexCasesByRepeatAndCase(candRuns, workflow);
                var baseCases = IndexCasesByRepeatAndCase(baseRuns, workflow);

                var diffs = new List<int?>(plannedCaseIds.Count * plannedRepeats);
                int wins = 0, bothPass = 0, bothFail = 0, losses = 0;

                var caseMeanList = new List<double>();
                var worstLowList = new List<double>();
                var worstHighList = new List<double>();

                foreach (var caseId in plannedCaseIds)
                {
                    var caseCompleteDiffs = new List<double>();
                    var caseWorstLow = new List<double>();
                    var caseWorstHigh = new List<double>();

                    for (var repeat = 1; repeat <= plannedRepeats; repeat++)
                    {
                        var cStatus = candCases.GetValueOrDefault((repeat, caseId))?.Status
                            ?? BenchmarkCaseExecutionStatus.Missing;
                        var bStatus = baseCases.GetValueOrDefault((repeat, caseId))?.Status
                            ?? BenchmarkCaseExecutionStatus.Missing;
                        var (pairStatus, diff) = ClassifyPair(cStatus, bStatus);
                        diffs.Add(diff);
                        switch (pairStatus)
                        {
                            case BenchmarkPairedCaseStatus.LeftOnlyPass: wins++; break;
                            case BenchmarkPairedCaseStatus.BothPass: bothPass++; break;
                            case BenchmarkPairedCaseStatus.BothFail: bothFail++; break;
                            case BenchmarkPairedCaseStatus.RightOnlyPass: losses++; break;
                        }

                        if (diff.HasValue)
                        {
                            caseCompleteDiffs.Add(diff.Value);
                        }

                        caseWorstLow.Add(diff ?? -1);
                        caseWorstHigh.Add(diff ?? +1);
                    }

                    if (caseCompleteDiffs.Count > 0)
                    {
                        caseMeanList.Add(caseCompleteDiffs.Average());
                    }

                    worstLowList.Add(caseWorstLow.Average());
                    worstHighList.Add(caseWorstHigh.Average());
                }

                var plannedPairs = plannedCaseIds.Count * plannedRepeats;
                var completePairs = diffs.Count(d => d.HasValue);
                var inputsIdentical = candidateArm == LunaContextExperimentHandler.ReducedContextVersion &&
                    baselineArm == LunaContextExperimentHandler.InstructionsVersion &&
                    workflow is "extraction" or "evaluation";

                contrasts.Add(new BenchmarkWithinProviderArmContrast(
                    ProviderIdentifier: anchor.ProviderIdentifier,
                    RequestedModel: anchor.RequestedModel,
                    CandidateArm: candidateArm,
                    BaselineArm: baselineArm,
                    Workflow: workflow,
                    IsExploratoryWithinProviderContrast: true,
                    InputsIdenticalBetweenArms: inputsIdentical,
                    PlannedPairs: plannedPairs,
                    CompletePairs: completePairs,
                    MissingPairs: plannedPairs - completePairs,
                    WinTieLoss: new BenchmarkWinTieLossSummary(wins, bothPass + bothFail, bothPass, bothFail, losses),
                    CaseWeightedMeanDifference: caseMeanList.Count == 0
                        ? null
                        : Math.Round(caseMeanList.Average(), 6, MidpointRounding.AwayFromZero),
                    WorstCaseMissingLowerBound: worstLowList.Count == 0
                        ? -1.0
                        : Math.Round(worstLowList.Average(), 6, MidpointRounding.AwayFromZero),
                    WorstCaseMissingUpperBound: worstHighList.Count == 0
                        ? 1.0
                        : Math.Round(worstHighList.Average(), 6, MidpointRounding.AwayFromZero)));
            }
        }

        return contrasts;
    }

    private static BenchmarkEnvelopeAndParitySummary BuildEnvelopeAndParitySummary(
        IReadOnlyList<BenchmarkRunTelemetry> leftRuns,
        IReadOnlyList<BenchmarkRunTelemetry> rightRuns,
        BenchmarkProviderEnvelopeDescriptor leftEnvelope,
        BenchmarkProviderEnvelopeDescriptor rightEnvelope,
        BenchmarkProviderParticipantSummary leftParticipant,
        BenchmarkProviderParticipantSummary rightParticipant,
        IReadOnlyList<string> workflows)
    {
        var mismatches = new HashSet<string>(StringComparer.Ordinal);
        if (leftRuns.Count == 0 || rightRuns.Count == 0)
        {
            mismatches.Add("missing_provider_runs");
        }

        var benchmarkVersions = leftRuns.Concat(rightRuns)
            .Select(r => r.BenchmarkVersion)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (benchmarkVersions.Length > 1)
        {
            mismatches.Add("benchmark_version_mismatch");
        }

        if (leftRuns.Any(r =>
                !string.Equals(r.ProviderEnvelope.ProviderIdentifier, leftEnvelope.ProviderIdentifier, StringComparison.Ordinal) ||
                !string.Equals(r.ProviderEnvelope.RequestedModel, leftEnvelope.RequestedModel, StringComparison.Ordinal)) ||
            rightRuns.Any(r =>
                !string.Equals(r.ProviderEnvelope.ProviderIdentifier, rightEnvelope.ProviderIdentifier, StringComparison.Ordinal) ||
                !string.Equals(r.ProviderEnvelope.RequestedModel, rightEnvelope.RequestedModel, StringComparison.Ordinal)))
        {
            mismatches.Add("provider_identity_mismatch");
        }

        if (!ExecutionBoundsEqual(leftEnvelope.ExecutionBounds, rightEnvelope.ExecutionBounds) ||
            leftRuns.Any(r => !ExecutionBoundsEqual(r.ProviderEnvelope.ExecutionBounds, leftEnvelope.ExecutionBounds)) ||
            rightRuns.Any(r => !ExecutionBoundsEqual(r.ProviderEnvelope.ExecutionBounds, rightEnvelope.ExecutionBounds)))
        {
            mismatches.Add("execution_bounds_mismatch");
        }

        var sharedArms = leftRuns.Select(r => r.Arm)
            .Intersect(rightRuns.Select(r => r.Arm), StringComparer.Ordinal)
            .ToArray();
        if (leftRuns.Count > 0 && rightRuns.Count > 0 && sharedArms.Length == 0)
        {
            mismatches.Add("no_shared_arms");
        }

        foreach (var arm in sharedArms)
        {
            var lArm = leftRuns.Where(r => r.Arm == arm).ToArray();
            var rArm = rightRuns.Where(r => r.Arm == arm).ToArray();

            foreach (var workflow in workflows)
            {
                var lWf = lArm.SelectMany(r => r.Workflows).Where(w => w.Workflow == workflow).ToArray();
                var rWf = rArm.SelectMany(r => r.Workflows).Where(w => w.Workflow == workflow).ToArray();
                if (lWf.Length == 0 || rWf.Length == 0)
                {
                    mismatches.Add($"missing_workflow_{workflow}");
                    continue;
                }

                var lCases = lArm.SelectMany(r => r.Cases).Where(c => c.Workflow == workflow).ToArray();
                var rCases = rArm.SelectMany(r => r.Cases).Where(c => c.Workflow == workflow).ToArray();
                var lExecutedCases = lCases.Where(c => c.Status != BenchmarkCaseExecutionStatus.Missing).ToArray();
                var rExecutedCases = rCases.Where(c => c.Status != BenchmarkCaseExecutionStatus.Missing).ToArray();

                if (!AllEqual(
                        lWf.Select(w => w.DatasetHash).Concat(lExecutedCases.Select(c => c.DatasetHash)),
                        rWf.Select(w => w.DatasetHash).Concat(rExecutedCases.Select(c => c.DatasetHash))))
                {
                    mismatches.Add("dataset_hash_mismatch");
                }

                if (!AllEqual(
                        lWf.Select(w => w.RubricHash).Concat(lExecutedCases.Select(c => c.RubricHash)),
                        rWf.Select(w => w.RubricHash).Concat(rExecutedCases.Select(c => c.RubricHash))))
                {
                    mismatches.Add("rubric_hash_mismatch");
                }

                if (!AllEqual(
                        lWf.Select(w => w.ScorerHash).Concat(lExecutedCases.Select(c => c.ScorerHash)),
                        rWf.Select(w => w.ScorerHash).Concat(rExecutedCases.Select(c => c.ScorerHash))))
                {
                    mismatches.Add("scorer_hash_mismatch");
                }

                if (!AllEqual(
                        lWf.Select(w => w.CanonicalSchemaHash).Concat(lExecutedCases.Select(c => c.CanonicalSchemaHash)),
                        rWf.Select(w => w.CanonicalSchemaHash).Concat(rExecutedCases.Select(c => c.CanonicalSchemaHash))))
                {
                    mismatches.Add("canonical_schema_hash_mismatch");
                }

                if (!AllEqual(
                        lWf.Select(w => w.PromptVersion).Concat(lExecutedCases.Select(c => c.PromptVersion)),
                        rWf.Select(w => w.PromptVersion).Concat(rExecutedCases.Select(c => c.PromptVersion))) ||
                    !AllEqual(
                        lWf.Select(w => w.PromptHash).Concat(lExecutedCases.Select(c => c.PromptHash)),
                        rWf.Select(w => w.PromptHash).Concat(rExecutedCases.Select(c => c.PromptHash))))
                {
                    mismatches.Add("prompt_hash_mismatch");
                }

                if (!AllEqual(lWf.Select(w => w.ProviderSchemaHash).Concat(lExecutedCases.Select(c => c.ProviderSchemaHash)), []) ||
                    !AllEqual(rWf.Select(w => w.ProviderSchemaHash).Concat(rExecutedCases.Select(c => c.ProviderSchemaHash)), []))
                {
                    mismatches.Add("provider_schema_hash_mismatch");
                }

                foreach (var sharedCaseId in lCases.Select(c => c.CaseId).Intersect(rCases.Select(c => c.CaseId), StringComparer.Ordinal))
                {
                    var knownContextHashes = lCases.Where(c => c.CaseId == sharedCaseId)
                        .Concat(rCases.Where(c => c.CaseId == sharedCaseId))
                        .Select(c => c.ContextHash)
                        .Where(h => h != BenchmarkTelemetryVersions.UnknownValue)
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();
                    if (knownContextHashes.Length > 1)
                    {
                        mismatches.Add("context_hash_mismatch");
                    }
                }
            }
        }

        var settingDiffs = new List<BenchmarkSettingDifference>();
        AddIfDifferent(settingDiffs, "providerIdentifier", leftEnvelope.ProviderIdentifier, rightEnvelope.ProviderIdentifier, "provider_identity");
        AddIfDifferent(settingDiffs, "requestedModel", leftEnvelope.RequestedModel, rightEnvelope.RequestedModel, "model_identity");
        AddIfDifferent(settingDiffs, "schemaEnvelopeMode", leftEnvelope.SchemaEnvelopeMode, rightEnvelope.SchemaEnvelopeMode, "option_a_schema_envelope_adaptation");
        AddIfDifferent(settingDiffs, "endpoint", leftEnvelope.ApiSettings.Endpoint, rightEnvelope.ApiSettings.Endpoint, "provider_api_surface");
        AddIfDifferent(settingDiffs, "apiSurface", leftEnvelope.ApiSettings.ApiSurface, rightEnvelope.ApiSettings.ApiSurface, "provider_api_surface");
        AddIfDifferent(settingDiffs, "apiVersion", leftEnvelope.ApiSettings.ApiVersion, rightEnvelope.ApiSettings.ApiVersion, "provider_api_surface");
        AddIfDifferent(settingDiffs, "requestWrapper", leftEnvelope.ApiSettings.RequestWrapper, rightEnvelope.ApiSettings.RequestWrapper, "message_wrapper");
        AddIfDifferent(settingDiffs, "storeSettingStatus", leftEnvelope.ApiSettings.StoreSettingStatus, rightEnvelope.ApiSettings.StoreSettingStatus, "retention_api_parameter");
        AddIfDifferent(settingDiffs, "temperatureStatus", leftEnvelope.ApiSettings.TemperatureStatus, rightEnvelope.ApiSettings.TemperatureStatus, "provider_default_sampling");
        AddIfDifferent(settingDiffs, "reasoningOrThinkingSetting", leftEnvelope.ApiSettings.ReasoningOrThinkingSetting, rightEnvelope.ApiSettings.ReasoningOrThinkingSetting, "provider_default_reasoning_or_thinking");
        AddIfDifferent(settingDiffs, "outputTokenParameter", leftEnvelope.ApiSettings.OutputTokenParameter, rightEnvelope.ApiSettings.OutputTokenParameter, "output_token_envelope");
        AddIfDifferent(settingDiffs, "outputTokenSemantics", leftEnvelope.ApiSettings.OutputTokenSemantics, rightEnvelope.ApiSettings.OutputTokenSemantics, "output_token_semantics");

        var schemaDiffs = workflows.Select(wf =>
        {
            var lEnv = leftEnvelope.Workflows.Single(w => w.Workflow == wf);
            var rEnv = rightEnvelope.Workflows.Single(w => w.Workflow == wf);
            return new BenchmarkWorkflowSchemaDifference(
                Workflow: wf,
                SchemaName: lEnv.SchemaName,
                SchemaVersion: lEnv.SchemaVersion,
                CanonicalSchemaHash: lEnv.CanonicalSchemaHash,
                LeftSchemaEnvelopeMode: lEnv.SchemaEnvelopeMode,
                RightSchemaEnvelopeMode: rEnv.SchemaEnvelopeMode,
                LeftProviderSchemaHash: lEnv.ProviderSchemaHash,
                RightProviderSchemaHash: rEnv.ProviderSchemaHash,
                ProviderSchemasIdentical: string.Equals(lEnv.ProviderSchemaHash, rEnv.ProviderSchemaHash, StringComparison.Ordinal),
                LeftStrippedConstraintCount: lEnv.StrippedConstraintCount,
                RightStrippedConstraintCount: rEnv.StrippedConstraintCount,
                LeftStrippedConstraints: lEnv.StrippedConstraints,
                RightStrippedConstraints: rEnv.StrippedConstraints,
                AuthoritativeLocalValidator: lEnv.AuthoritativeLocalValidator);
        }).ToArray();

        var missingMeta = new HashSet<string>(StringComparer.Ordinal);
        if (leftEnvelope.ApiSettings.Region == BenchmarkTelemetryVersions.UnknownValue)
        {
            missingMeta.Add("left_region_unknown");
        }

        if (rightEnvelope.ApiSettings.Region == BenchmarkTelemetryVersions.UnknownValue)
        {
            missingMeta.Add("right_region_unknown");
        }

        if (leftParticipant.ModelSnapshots.Count == 0)
        {
            missingMeta.Add("left_dated_snapshot_unknown");
        }
        else if (leftParticipant.ModelSnapshots.Count > 1)
        {
            missingMeta.Add("left_multiple_dated_snapshots");
        }

        if (rightParticipant.ModelSnapshots.Count == 0)
        {
            missingMeta.Add("right_dated_snapshot_unknown");
        }
        else if (rightParticipant.ModelSnapshots.Count > 1)
        {
            missingMeta.Add("right_multiple_dated_snapshots");
        }

        if (leftParticipant.SourceRevisions.Contains(BenchmarkTelemetryVersions.UnknownValue, StringComparer.Ordinal))
        {
            missingMeta.Add("left_source_revision_unknown");
        }

        if (rightParticipant.SourceRevisions.Contains(BenchmarkTelemetryVersions.UnknownValue, StringComparer.Ordinal))
        {
            missingMeta.Add("right_source_revision_unknown");
        }

        var allRevisions = leftParticipant.SourceRevisions
            .Concat(rightParticipant.SourceRevisions)
            .Where(r => r != BenchmarkTelemetryVersions.UnknownValue)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (allRevisions.Length > 1)
        {
            missingMeta.Add("source_revision_differs_between_runs");
        }

        if (leftRuns.Any(r => !r.Usage.IsComplete))
        {
            missingMeta.Add("left_token_usage_incomplete");
        }

        if (rightRuns.Any(r => !r.Usage.IsComplete))
        {
            missingMeta.Add("right_token_usage_incomplete");
        }

        if (leftRuns.All(r => r.Usage.ReasoningOutputTokens is null))
        {
            missingMeta.Add("left_reasoning_tokens_unreported");
        }

        if (rightRuns.All(r => r.Usage.ReasoningOutputTokens is null))
        {
            missingMeta.Add("right_reasoning_tokens_unreported");
        }

        if (leftRuns.All(r => r.Usage.CachedInputTokens is null && r.Usage.CacheCreationInputTokens is null))
        {
            missingMeta.Add("left_cache_tokens_unreported");
        }

        if (rightRuns.All(r => r.Usage.CachedInputTokens is null && r.Usage.CacheCreationInputTokens is null))
        {
            missingMeta.Add("right_cache_tokens_unreported");
        }

        var isMatched = mismatches.Count == 0;
        var classification = !isMatched
            ? "unmatched_incompatible_runs"
            : settingDiffs.Count > 0 || schemaDiffs.Any(s => !s.ProviderSchemasIdentical)
                ? "provider_plus_envelope_workflow_comparison"
                : "matched_same_envelope_comparison";

        return new BenchmarkEnvelopeAndParitySummary(
            IsMatchedCorpusAndScorer: isMatched,
            ComparisonClassification: classification,
            ParityMismatches: mismatches.Order(StringComparer.Ordinal).ToArray(),
            SettingDifferences: settingDiffs,
            WorkflowSchemaDifferences: schemaDiffs,
            MissingOrUnknownMetadata: missingMeta.Order(StringComparer.Ordinal).ToArray());
    }

    private static BenchmarkProviderParticipantSummary BuildParticipantSummary(
        IReadOnlyList<BenchmarkRunTelemetry> runs,
        BenchmarkProviderEnvelopeDescriptor anchor)
    {
        var executedCases = runs.SelectMany(r => r.Cases)
            .Where(c => c.Status != BenchmarkCaseExecutionStatus.Missing)
            .ToArray();

        var returnedModels = executedCases
            .Select(c => c.ReturnedModel)
            .Where(m => m != BenchmarkTelemetryVersions.UnknownValue)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (returnedModels.Length == 0)
        {
            returnedModels = [BenchmarkTelemetryVersions.UnknownValue];
        }

        var snapshots = executedCases
            .Where(c => c.SnapshotStatus == BenchmarkSnapshotStatus.DatedSnapshot &&
                        c.ModelSnapshot != BenchmarkTelemetryVersions.UnknownValue)
            .Select(c => c.ModelSnapshot)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var snapshotStatus = executedCases.Length == 0
            ? BenchmarkTelemetryVersions.UnknownValue
            : snapshots.Length == 0
                ? (executedCases.Any(c => c.SnapshotStatus == BenchmarkSnapshotStatus.UndatedModelIdentifier)
                    ? "undated_identifier_only"
                    : BenchmarkTelemetryVersions.UnknownValue)
                : snapshots.Length > 1
                    ? "multiple_dated_snapshots"
                    : executedCases.All(c => c.SnapshotStatus == BenchmarkSnapshotStatus.DatedSnapshot)
                        ? "single_dated_snapshot"
                        : "mixed_dated_and_unknown";

        var sourceRevisions = runs
            .Select(r => BenchmarkFingerprintCalculator.ResolveSourceRevision(r.SourceRevision))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (sourceRevisions.Length == 0)
        {
            sourceRevisions = [BenchmarkTelemetryVersions.UnknownValue];
        }

        return new BenchmarkProviderParticipantSummary(
            ProviderIdentifier: anchor.ProviderIdentifier,
            RequestedModel: anchor.RequestedModel,
            SchemaEnvelopeMode: anchor.SchemaEnvelopeMode,
            ReturnedModels: returnedModels,
            ModelSnapshots: snapshots,
            SnapshotStatus: snapshotStatus,
            SourceRevisions: sourceRevisions,
            RunCount: runs.Count);
    }

    private static BenchmarkWorkflowSideAggregate BuildSideAggregate(IReadOnlyList<BenchmarkCaseTelemetry> cases)
    {
        var planned = cases.Count;
        var executed = cases.Where(c => c.Status != BenchmarkCaseExecutionStatus.Missing).ToArray();
        var missing = planned - executed.Length;
        var passed = executed.Count(c => c.Status == BenchmarkCaseExecutionStatus.Passed);
        var failed = executed.Length - passed;
        var completedWithoutProviderFailure = executed.Count(c =>
            !c.FailureClassifications.Contains(BenchmarkFailureClassification.Provider) &&
            !c.FailureClassifications.Contains(BenchmarkFailureClassification.Refusal) &&
            !c.FailureClassifications.Contains(BenchmarkFailureClassification.Timeout));

        var caseSamples = cases.Where(c => c.TotalLatencyMs.HasValue).Select(c => c.TotalLatencyMs!.Value).ToArray();
        var allAttempts = executed.SelectMany(c => c.Attempts).ToArray();
        var totalAttempts = executed.Sum(c => c.AttemptCount);
        var attemptSamples = allAttempts.Where(a => a.LatencyMs.HasValue).Select(a => a.LatencyMs!.Value).ToArray();

        return new BenchmarkWorkflowSideAggregate(
            PlannedCases: planned,
            ExecutedCases: executed.Length,
            MissingCases: missing,
            CompletedWithoutProviderFailureCount: completedWithoutProviderFailure,
            PassedCases: passed,
            FailedCases: failed,
            PassRateOverExecuted: executed.Length == 0 ? null : Math.Round((double)passed / executed.Length, 6, MidpointRounding.AwayFromZero),
            PassRateOverPlanned: planned == 0 ? null : Math.Round((double)passed / planned, 6, MidpointRounding.AwayFromZero),
            TotalAttempts: totalAttempts,
            TotalRetries: executed.Sum(c => c.RetryCount),
            CasesSucceededAfterRetry: executed.Count(c => c.SucceededAfterRetry),
            CasesFailedAfterRetries: executed.Count(c => c.FailedAfterRetries),
            ValidationFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.Validation)),
            ResponseDecodeFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.ResponseDecode)),
            ProvenanceFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.Provenance)),
            ProviderFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.Provider)),
            RefusalFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.Refusal)),
            TimeoutFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.Timeout)),
            ScorerFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.Scorer)),
            RubricOrAdjudicationFailureCount: executed.Count(c => c.FailureClassifications.Contains(BenchmarkFailureClassification.RubricOrAdjudication)),
            CaseLatency: BenchmarkRunTelemetryFactory.ComputeLatencyDistribution(caseSamples, planned),
            AttemptLatency: BenchmarkRunTelemetryFactory.ComputeLatencyDistribution(attemptSamples, totalAttempts),
            Usage: BenchmarkRunTelemetryFactory.AggregateAttempts(allAttempts, planned, executed.Length));
    }

    private static Dictionary<(int RepeatIndex, string CaseId), BenchmarkCaseTelemetry> IndexCasesByRepeatAndCase(
        IReadOnlyList<BenchmarkRunTelemetry> runs,
        string workflow)
    {
        var map = new Dictionary<(int, string), BenchmarkCaseTelemetry>();
        foreach (var run in runs)
        {
            foreach (var c in run.Cases.Where(c => c.Workflow == workflow))
            {
                map[(Math.Max(1, c.RepeatIndex), c.CaseId)] = c;
            }
        }

        return map;
    }

    private static BenchmarkCaseTelemetry CreateMissingPlaceholderCase(
        string caseId,
        string workflow,
        string arm,
        int repeatIndex) =>
        new(
            CaseId: caseId,
            Workflow: workflow,
            Arm: arm,
            RepeatIndex: repeatIndex,
            CaseOrderIndex: null,
            Status: BenchmarkCaseExecutionStatus.Missing,
            RequestedProvider: BenchmarkTelemetryVersions.UnknownValue,
            RequestedModel: BenchmarkTelemetryVersions.UnknownValue,
            ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
            ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
            SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
            DatasetHash: BenchmarkTelemetryVersions.UnknownValue,
            RubricHash: BenchmarkTelemetryVersions.UnknownValue,
            ScorerHash: BenchmarkTelemetryVersions.UnknownValue,
            PromptVersion: BenchmarkTelemetryVersions.UnknownValue,
            PromptHash: BenchmarkTelemetryVersions.UnknownValue,
            SchemaVersion: BenchmarkTelemetryVersions.UnknownValue,
            CanonicalSchemaHash: BenchmarkTelemetryVersions.UnknownValue,
            ProviderSchemaHash: BenchmarkTelemetryVersions.UnknownValue,
            ContextHash: BenchmarkTelemetryVersions.UnknownValue,
            StartedAtUtc: null,
            CompletedAtUtc: null,
            TotalLatencyMs: null,
            AttemptCount: 0,
            RetryCount: 0,
            SucceededAfterRetry: false,
            FailedAfterRetries: false,
            FailureClassifications: [],
            V2ResultCodes: [],
            Diagnostics: [],
            Usage: BenchmarkRunTelemetryFactory.AggregateAttempts([], plannedCases: 1, executedCases: 0),
            Attempts: []);

    private static (BenchmarkPairedCaseStatus Status, int? PassDifference) ClassifyPair(
        BenchmarkCaseExecutionStatus left,
        BenchmarkCaseExecutionStatus right) =>
        (left, right) switch
        {
            (BenchmarkCaseExecutionStatus.Missing, _) or (_, BenchmarkCaseExecutionStatus.Missing) =>
                (BenchmarkPairedCaseStatus.IncompleteMissing, null),
            (BenchmarkCaseExecutionStatus.Passed, BenchmarkCaseExecutionStatus.Failed) =>
                (BenchmarkPairedCaseStatus.LeftOnlyPass, +1),
            (BenchmarkCaseExecutionStatus.Passed, BenchmarkCaseExecutionStatus.Passed) =>
                (BenchmarkPairedCaseStatus.BothPass, 0),
            (BenchmarkCaseExecutionStatus.Failed, BenchmarkCaseExecutionStatus.Failed) =>
                (BenchmarkPairedCaseStatus.BothFail, 0),
            (BenchmarkCaseExecutionStatus.Failed, BenchmarkCaseExecutionStatus.Passed) =>
                (BenchmarkPairedCaseStatus.RightOnlyPass, -1),
            _ => (BenchmarkPairedCaseStatus.IncompleteMissing, null)
        };

    private static bool ExecutionBoundsEqual(
        BenchmarkExecutionBoundsDescriptor left,
        BenchmarkExecutionBoundsDescriptor right) =>
        left.MaximumInputBytesPerAttempt == right.MaximumInputBytesPerAttempt &&
        left.MaximumRequestBytesPerAttempt == right.MaximumRequestBytesPerAttempt &&
        left.MaximumResponseBytesPerAttempt == right.MaximumResponseBytesPerAttempt &&
        left.MaximumOutputTokensPerAttempt == right.MaximumOutputTokensPerAttempt &&
        left.MaximumRetriesPerCase == right.MaximumRetriesPerCase &&
        left.MaximumAttemptsPerCase == right.MaximumAttemptsPerCase &&
        left.CallDeadlineSeconds == right.CallDeadlineSeconds;

    private static bool AllEqual(IEnumerable<string> leftValues, IEnumerable<string> rightValues)
    {
        var distinct = leftValues.Concat(rightValues).Distinct(StringComparer.Ordinal).ToArray();
        return distinct.Length == 1 && distinct[0] != BenchmarkTelemetryVersions.UnknownValue;
    }

    private static void AddIfDifferent(
        List<BenchmarkSettingDifference> list,
        string name,
        string leftValue,
        string rightValue,
        string classification)
    {
        if (!string.Equals(leftValue, rightValue, StringComparison.Ordinal))
        {
            list.Add(new BenchmarkSettingDifference(name, leftValue, rightValue, classification));
        }
    }

    private static double? GetPreRegisteredThreshold(string workflow, BenchmarkComparisonOptions options) =>
        workflow switch
        {
            "extraction" when options.ExtractionImprovementMargin.HasValue => +options.ExtractionImprovementMargin.Value,
            "retrieval" when options.RetrievalNonInferiorityMargin.HasValue => -options.RetrievalNonInferiorityMargin.Value,
            "evaluation" when options.EvaluationNonInferiorityMargin.HasValue => -options.EvaluationNonInferiorityMargin.Value,
            _ => null
        };

    private static bool HasAllPreRegisteredMargins(BenchmarkComparisonOptions options) =>
        options.ExtractionImprovementMargin.HasValue &&
        options.RetrievalNonInferiorityMargin.HasValue &&
        options.EvaluationNonInferiorityMargin.HasValue;

    private static void ValidateMargins(BenchmarkComparisonOptions options)
    {
        if (options.ExtractionImprovementMargin is <= 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options.ExtractionImprovementMargin));
        }

        if (options.RetrievalNonInferiorityMargin is <= 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options.RetrievalNonInferiorityMargin));
        }

        if (options.EvaluationNonInferiorityMargin is <= 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options.EvaluationNonInferiorityMargin));
        }
    }

    private static double[] BuildLogFactorials(int maxN)
    {
        var table = new double[maxN + 1];
        for (var i = 2; i <= maxN; i++)
        {
            table[i] = table[i - 1] + Math.Log(i);
        }

        return table;
    }

    private static double BinomialUpperTail(int k, int n, double p, double[] logFact)
    {
        if (p <= 0.0)
        {
            return k == 0 ? 1.0 : 0.0;
        }

        if (p >= 1.0)
        {
            return 1.0;
        }

        double sum = 0.0;
        for (var i = k; i <= n; i++)
        {
            sum += BinomialPmf(i, n, p, logFact);
        }

        return Math.Min(1.0, sum);
    }

    private static double BinomialLowerTail(int k, int n, double p, double[] logFact)
    {
        if (p <= 0.0)
        {
            return 1.0;
        }

        if (p >= 1.0)
        {
            return k == n ? 1.0 : 0.0;
        }

        double sum = 0.0;
        for (var i = 0; i <= k; i++)
        {
            sum += BinomialPmf(i, n, p, logFact);
        }

        return Math.Min(1.0, sum);
    }

    private static double BinomialPmf(int k, int n, double p, double[] logFact)
    {
        var logChoose = logFact[n] - logFact[k] - logFact[n - k];
        var logProb = logChoose +
            (k == 0 ? 0.0 : k * Math.Log(p)) +
            (k == n ? 0.0 : (n - k) * Math.Log(1.0 - p));
        return Math.Exp(logProb);
    }
}
