using System.Globalization;

namespace ProviderBenchmark;

public enum BenchmarkRateSourceKind
{
    OfficialPublishedPricing,
    OwnerSupplied
}

public enum BenchmarkReasoningBillingMode
{
    IncludedInOutputTokens,
    SeparateFromOutputTokens
}

public sealed record BenchmarkRateCard(
    string ProviderIdentifier,
    string ModelIdentifier,
    DateOnly EffectiveDate,
    BenchmarkRateSourceKind SourceKind,
    decimal InputUsdPerMillionTokens,
    decimal OutputUsdPerMillionTokens,
    string? SourceReference = null,
    decimal? CachedInputUsdPerMillionTokens = null,
    decimal? CacheCreationInputUsdPerMillionTokens = null,
    BenchmarkReasoningBillingMode ReasoningBillingMode = BenchmarkReasoningBillingMode.IncludedInOutputTokens,
    decimal? ReasoningOutputUsdPerMillionTokens = null,
    int? StandardTierMaxInputTokens = null,
    decimal? LongContextInputUsdPerMillionTokens = null,
    decimal? LongContextOutputUsdPerMillionTokens = null,
    decimal? LongContextCachedInputUsdPerMillionTokens = null,
    decimal? LongContextCacheCreationInputUsdPerMillionTokens = null,
    decimal InferenceMultiplier = 1.0m)
{
    public void Validate()
    {
        if (!BenchmarkProviderSelection.TryResolve(ProviderIdentifier, ModelIdentifier, out _, out _))
        {
            throw new ArgumentException("Rate card must target a supported benchmark provider and model.");
        }

        if (EffectiveDate == default)
        {
            throw new ArgumentException("Rate card requires an explicit effective or verified date.", nameof(EffectiveDate));
        }

        if (!Enum.IsDefined(SourceKind))
        {
            throw new ArgumentOutOfRangeException(nameof(SourceKind));
        }

        if (!Enum.IsDefined(ReasoningBillingMode))
        {
            throw new ArgumentOutOfRangeException(nameof(ReasoningBillingMode));
        }

        ValidateRate(InputUsdPerMillionTokens, nameof(InputUsdPerMillionTokens));
        ValidateRate(OutputUsdPerMillionTokens, nameof(OutputUsdPerMillionTokens));
        ValidateOptionalRate(CachedInputUsdPerMillionTokens, nameof(CachedInputUsdPerMillionTokens));
        ValidateOptionalRate(CacheCreationInputUsdPerMillionTokens, nameof(CacheCreationInputUsdPerMillionTokens));
        ValidateOptionalRate(ReasoningOutputUsdPerMillionTokens, nameof(ReasoningOutputUsdPerMillionTokens));
        ValidateOptionalRate(LongContextInputUsdPerMillionTokens, nameof(LongContextInputUsdPerMillionTokens));
        ValidateOptionalRate(LongContextOutputUsdPerMillionTokens, nameof(LongContextOutputUsdPerMillionTokens));
        ValidateOptionalRate(LongContextCachedInputUsdPerMillionTokens, nameof(LongContextCachedInputUsdPerMillionTokens));
        ValidateOptionalRate(LongContextCacheCreationInputUsdPerMillionTokens, nameof(LongContextCacheCreationInputUsdPerMillionTokens));

        if (StandardTierMaxInputTokens is <= 0 or > 10_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(StandardTierMaxInputTokens));
        }

        if (InferenceMultiplier is <= 0m or > 100m)
        {
            throw new ArgumentOutOfRangeException(nameof(InferenceMultiplier));
        }

        if (SourceReference is not null && !BenchmarkCostEstimator.IsSafeSourceReference(SourceReference))
        {
            throw new ArgumentException(
                "Rate card source reference must be one of 'official-pricing', 'openai-pricing', 'anthropic-pricing', 'owner-supplied', or 'owner-rate-card' (optionally suffixed with '-YYYY-MM-DD').",
                nameof(SourceReference));
        }
    }

    private static void ValidateRate(decimal rate, string paramName)
    {
        if (rate is < 0m or > 10_000m)
        {
            throw new ArgumentOutOfRangeException(paramName);
        }
    }

    private static void ValidateOptionalRate(decimal? rate, string paramName)
    {
        if (rate.HasValue)
        {
            ValidateRate(rate.Value, paramName);
        }
    }
}

public sealed record BenchmarkRateMetadata(
    string ProviderIdentifier,
    string ModelIdentifier,
    string EffectiveDate,
    BenchmarkRateSourceKind SourceKind,
    string? SourceReference,
    decimal InputUsdPerMillionTokens,
    decimal OutputUsdPerMillionTokens,
    decimal? CachedInputUsdPerMillionTokens,
    decimal? CacheCreationInputUsdPerMillionTokens,
    BenchmarkReasoningBillingMode ReasoningBillingMode,
    decimal? ReasoningOutputUsdPerMillionTokens,
    int? StandardTierMaxInputTokens,
    decimal? LongContextInputUsdPerMillionTokens,
    decimal? LongContextOutputUsdPerMillionTokens,
    decimal InferenceMultiplier,
    decimal? LongContextCachedInputUsdPerMillionTokens = null,
    decimal? LongContextCacheCreationInputUsdPerMillionTokens = null);

public sealed record BenchmarkAttemptCostEstimate(
    int AttemptNumber,
    string AppliedPricingTier,
    bool IsComplete,
    decimal? ExactEstimatedUsd,
    decimal? RoundedEstimatedUsd,
    decimal? UncachedInputUsd,
    decimal? CachedInputUsd,
    decimal? CacheCreationInputUsd,
    decimal? OutputUsd,
    decimal? ReasoningIncludedSubcomponentUsd,
    decimal? ReasoningSeparateUsd,
    IReadOnlyList<string> MissingComponents,
    IReadOnlyList<string> UnreportedSubcomponents);

public sealed record BenchmarkCaseCostEstimate(
    string CaseId,
    string Workflow,
    BenchmarkCaseExecutionStatus Status,
    bool IsComplete,
    int AttemptCount,
    int PricedAttemptCount,
    int UnpricedOrPartialAttemptCount,
    int LongContextAttemptCount,
    decimal? ExactEstimatedUsd,
    decimal? RoundedEstimatedUsd,
    decimal? UncachedInputUsd,
    decimal? CachedInputUsd,
    decimal? CacheCreationInputUsd,
    decimal? OutputUsd,
    decimal? ReasoningIncludedSubcomponentUsd,
    decimal? ReasoningSeparateUsd,
    IReadOnlyList<string> MissingComponents,
    IReadOnlyList<string> UnreportedSubcomponents,
    IReadOnlyList<BenchmarkAttemptCostEstimate> Attempts);

public sealed record BenchmarkWorkflowCostEstimate(
    string Workflow,
    string Arm,
    bool IsComplete,
    int PlannedCaseCount,
    int ExecutedCaseCount,
    int MissingCaseCount,
    int TotalAttempts,
    int PricedAttemptCount,
    int UnpricedOrPartialAttemptCount,
    int LongContextAttemptCount,
    decimal? ExactEstimatedUsd,
    decimal? RoundedEstimatedUsd,
    decimal? UncachedInputUsd,
    decimal? CachedInputUsd,
    decimal? CacheCreationInputUsd,
    decimal? OutputUsd,
    decimal? ReasoningIncludedSubcomponentUsd,
    decimal? ReasoningSeparateUsd,
    IReadOnlyList<string> MissingComponents,
    IReadOnlyList<string> UnreportedSubcomponents);

public sealed record BenchmarkRunCostEstimate(
    string EstimateVersion,
    string Currency,
    string UnitBasis,
    string RoundingMode,
    int RoundingDecimals,
    string CostBasis,
    bool IsEstimated,
    bool IsBilledCost,
    bool IsComplete,
    BenchmarkRateMetadata RateMetadata,
    string Arm,
    int RepeatIndex,
    int PlannedCaseCount,
    int ExecutedCaseCount,
    int MissingCaseCount,
    int TotalAttempts,
    int PricedAttemptCount,
    int UnpricedOrPartialAttemptCount,
    int LongContextAttemptCount,
    decimal? ExactEstimatedUsd,
    decimal? RoundedEstimatedUsd,
    decimal? UncachedInputUsd,
    decimal? CachedInputUsd,
    decimal? CacheCreationInputUsd,
    decimal? OutputUsd,
    decimal? ReasoningIncludedSubcomponentUsd,
    decimal? ReasoningSeparateUsd,
    IReadOnlyList<string> MissingComponents,
    IReadOnlyList<string> UnreportedSubcomponents,
    IReadOnlyList<BenchmarkWorkflowCostEstimate> Workflows,
    IReadOnlyList<BenchmarkCaseCostEstimate> Cases);

public sealed record BenchmarkProviderCostSummary(
    string EstimateVersion,
    string Currency,
    string UnitBasis,
    string RoundingMode,
    int RoundingDecimals,
    string CostBasis,
    bool IsEstimated,
    bool IsBilledCost,
    bool IsComplete,
    string ProviderIdentifier,
    string ModelIdentifier,
    BenchmarkRateMetadata? RateMetadata,
    int RunCount,
    int PlannedCaseCount,
    int ExecutedCaseCount,
    int MissingCaseCount,
    int TotalAttempts,
    int PricedAttemptCount,
    int UnpricedOrPartialAttemptCount,
    int LongContextAttemptCount,
    decimal? ExactEstimatedUsd,
    decimal? RoundedEstimatedUsd,
    decimal? UncachedInputUsd,
    decimal? CachedInputUsd,
    decimal? CacheCreationInputUsd,
    decimal? OutputUsd,
    decimal? ReasoningIncludedSubcomponentUsd,
    decimal? ReasoningSeparateUsd,
    IReadOnlyList<string> MissingComponents,
    IReadOnlyList<string> UnreportedSubcomponents,
    IReadOnlyList<BenchmarkRunCostEstimate> Runs);

public static class BenchmarkCostEstimator
{
    public const decimal TokensPerMillion = 1_000_000m;
    public const int DefaultRoundingDecimals = 6;
    public const int ExactScaleDecimals = 10;
    public const string CostBasisLabel = "estimated_from_reported_usage_not_billed_invoice";

    private static readonly string[] AllowedRateSourceReferencePrefixes =
    [
        "official-pricing",
        "openai-pricing",
        "anthropic-pricing",
        "owner-supplied",
        "owner-rate-card"
    ];

    public static bool IsSafeSourceReference(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 48)
        {
            return false;
        }

        foreach (var prefix in AllowedRateSourceReferencePrefixes)
        {
            if (string.Equals(value, prefix, StringComparison.Ordinal))
            {
                return true;
            }

            var datedPrefix = prefix + "-";
            if (value.StartsWith(datedPrefix, StringComparison.Ordinal))
            {
                var datePart = value[datedPrefix.Length..];
                if (DateOnly.TryParseExact(
                        datePart,
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out _))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static BenchmarkRunCostEstimate EstimateRun(
        BenchmarkRunTelemetry telemetry,
        BenchmarkRateCard rateCard,
        int roundingDecimals = DefaultRoundingDecimals)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(rateCard);
        rateCard.Validate();
        if (roundingDecimals is < 2 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(roundingDecimals));
        }

        if (!string.Equals(telemetry.ProviderEnvelope.ProviderIdentifier, rateCard.ProviderIdentifier, StringComparison.Ordinal) ||
            !string.Equals(telemetry.ProviderEnvelope.RequestedModel, rateCard.ModelIdentifier, StringComparison.Ordinal))
        {
            throw new ArgumentException("Rate card provider and model must match the telemetry run's requested provider and model.");
        }

        var rateMeta = ToMetadata(rateCard);
        var caseEstimates = telemetry.Cases
            .Select(caseTelemetry => EstimateCase(caseTelemetry, rateCard, roundingDecimals))
            .ToArray();

        var workflowEstimates = telemetry.Workflows
            .Select(wf => AggregateWorkflow(
                wf.Workflow,
                wf.Arm,
                caseEstimates.Where(c => c.Workflow == wf.Workflow).ToArray(),
                roundingDecimals))
            .ToArray();

        var missingSet = new HashSet<string>(StringComparer.Ordinal);
        var unreportedSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in caseEstimates)
        {
            foreach (var m in c.MissingComponents)
            {
                missingSet.Add(m);
            }

            foreach (var u in c.UnreportedSubcomponents)
            {
                unreportedSet.Add(u);
            }
        }

        var planned = caseEstimates.Length;
        var missingCases = caseEstimates.Count(c => c.Status == BenchmarkCaseExecutionStatus.Missing);
        var executed = planned - missingCases;
        if (missingCases > 0)
        {
            missingSet.Add("missing_planned_cases");
        }

        var allAttempts = caseEstimates.SelectMany(c => c.Attempts).ToArray();
        var totalAttempts = allAttempts.Length;
        var pricedAttempts = allAttempts.Count(a => a.IsComplete);
        var unpricedAttempts = totalAttempts - pricedAttempts;
        var longContextAttempts = allAttempts.Count(a => a.AppliedPricingTier == "long_context");

        var (exactTotal, roundedTotal) = AggregateCaseTotals(caseEstimates, roundingDecimals);
        var isComplete = missingCases == 0 && unpricedAttempts == 0 && missingSet.Count == 0;

        return new BenchmarkRunCostEstimate(
            EstimateVersion: BenchmarkTelemetryVersions.CostEstimateVersion,
            Currency: "USD",
            UnitBasis: "usd_per_1000000_tokens",
            RoundingMode: "MidpointRounding.AwayFromZero",
            RoundingDecimals: roundingDecimals,
            CostBasis: CostBasisLabel,
            IsEstimated: true,
            IsBilledCost: false,
            IsComplete: isComplete,
            RateMetadata: rateMeta,
            Arm: telemetry.Arm,
            RepeatIndex: telemetry.RepeatIndex,
            PlannedCaseCount: planned,
            ExecutedCaseCount: executed,
            MissingCaseCount: missingCases,
            TotalAttempts: totalAttempts,
            PricedAttemptCount: pricedAttempts,
            UnpricedOrPartialAttemptCount: unpricedAttempts,
            LongContextAttemptCount: longContextAttempts,
            ExactEstimatedUsd: exactTotal,
            RoundedEstimatedUsd: roundedTotal,
            UncachedInputUsd: SumDecimals(allAttempts.Select(a => a.UncachedInputUsd)),
            CachedInputUsd: SumDecimals(allAttempts.Select(a => a.CachedInputUsd)),
            CacheCreationInputUsd: SumDecimals(allAttempts.Select(a => a.CacheCreationInputUsd)),
            OutputUsd: SumDecimals(allAttempts.Select(a => a.OutputUsd)),
            ReasoningIncludedSubcomponentUsd: SumDecimals(allAttempts.Select(a => a.ReasoningIncludedSubcomponentUsd)),
            ReasoningSeparateUsd: SumDecimals(allAttempts.Select(a => a.ReasoningSeparateUsd)),
            MissingComponents: missingSet.Order(StringComparer.Ordinal).ToArray(),
            UnreportedSubcomponents: unreportedSet.Order(StringComparer.Ordinal).ToArray(),
            Workflows: workflowEstimates,
            Cases: caseEstimates);
    }

    public static BenchmarkProviderCostSummary EstimateProviderRuns(
        IReadOnlyList<BenchmarkRunTelemetry> runs,
        string providerIdentifier,
        string modelIdentifier,
        BenchmarkRateCard? rateCard,
        int roundingDecimals = DefaultRoundingDecimals)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (roundingDecimals is < 2 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(roundingDecimals));
        }

        if (rateCard is null)
        {
            var plannedTotal = runs.Sum(r => r.PlannedCaseCount);
            var executedTotal = runs.Sum(r => r.ExecutedCaseCount);
            var missingTotal = runs.Sum(r => r.MissingCaseCount);
            var attemptsTotal = runs.Sum(r => r.TotalAttempts);
            return new BenchmarkProviderCostSummary(
                EstimateVersion: BenchmarkTelemetryVersions.CostEstimateVersion,
                Currency: "USD",
                UnitBasis: "usd_per_1000000_tokens",
                RoundingMode: "MidpointRounding.AwayFromZero",
                RoundingDecimals: roundingDecimals,
                CostBasis: CostBasisLabel,
                IsEstimated: true,
                IsBilledCost: false,
                IsComplete: false,
                ProviderIdentifier: providerIdentifier,
                ModelIdentifier: modelIdentifier,
                RateMetadata: null,
                RunCount: runs.Count,
                PlannedCaseCount: plannedTotal,
                ExecutedCaseCount: executedTotal,
                MissingCaseCount: missingTotal,
                TotalAttempts: attemptsTotal,
                PricedAttemptCount: 0,
                UnpricedOrPartialAttemptCount: attemptsTotal,
                LongContextAttemptCount: 0,
                ExactEstimatedUsd: null,
                RoundedEstimatedUsd: null,
                UncachedInputUsd: null,
                CachedInputUsd: null,
                CacheCreationInputUsd: null,
                OutputUsd: null,
                ReasoningIncludedSubcomponentUsd: null,
                ReasoningSeparateUsd: null,
                MissingComponents: ["missing_rate_card"],
                UnreportedSubcomponents: [],
                Runs: []);
        }

        var runEstimates = runs
            .Select(run => EstimateRun(run, rateCard, roundingDecimals))
            .ToArray();

        var missingSet = runEstimates.SelectMany(r => r.MissingComponents)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        var unreportedSet = runEstimates.SelectMany(r => r.UnreportedSubcomponents)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (runs.Count == 0)
        {
            missingSet.Add("no_runs_supplied");
        }

        var allCases = runEstimates.SelectMany(r => r.Cases).ToArray();
        var allAttempts = allCases.SelectMany(c => c.Attempts).ToArray();
        var (exactTotal, roundedTotal) = AggregateCaseTotals(allCases, roundingDecimals);
        var isComplete = runs.Count > 0 && runEstimates.All(r => r.IsComplete) && missingSet.Count == 0;

        return new BenchmarkProviderCostSummary(
            EstimateVersion: BenchmarkTelemetryVersions.CostEstimateVersion,
            Currency: "USD",
            UnitBasis: "usd_per_1000000_tokens",
            RoundingMode: "MidpointRounding.AwayFromZero",
            RoundingDecimals: roundingDecimals,
            CostBasis: CostBasisLabel,
            IsEstimated: true,
            IsBilledCost: false,
            IsComplete: isComplete,
            ProviderIdentifier: providerIdentifier,
            ModelIdentifier: modelIdentifier,
            RateMetadata: ToMetadata(rateCard),
            RunCount: runs.Count,
            PlannedCaseCount: runEstimates.Sum(r => r.PlannedCaseCount),
            ExecutedCaseCount: runEstimates.Sum(r => r.ExecutedCaseCount),
            MissingCaseCount: runEstimates.Sum(r => r.MissingCaseCount),
            TotalAttempts: runEstimates.Sum(r => r.TotalAttempts),
            PricedAttemptCount: runEstimates.Sum(r => r.PricedAttemptCount),
            UnpricedOrPartialAttemptCount: runEstimates.Sum(r => r.UnpricedOrPartialAttemptCount),
            LongContextAttemptCount: runEstimates.Sum(r => r.LongContextAttemptCount),
            ExactEstimatedUsd: exactTotal,
            RoundedEstimatedUsd: roundedTotal,
            UncachedInputUsd: SumDecimals(allAttempts.Select(a => a.UncachedInputUsd)),
            CachedInputUsd: SumDecimals(allAttempts.Select(a => a.CachedInputUsd)),
            CacheCreationInputUsd: SumDecimals(allAttempts.Select(a => a.CacheCreationInputUsd)),
            OutputUsd: SumDecimals(allAttempts.Select(a => a.OutputUsd)),
            ReasoningIncludedSubcomponentUsd: SumDecimals(allAttempts.Select(a => a.ReasoningIncludedSubcomponentUsd)),
            ReasoningSeparateUsd: SumDecimals(allAttempts.Select(a => a.ReasoningSeparateUsd)),
            MissingComponents: missingSet.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            UnreportedSubcomponents: unreportedSet,
            Runs: runEstimates);
    }

    public static BenchmarkAttemptCostEstimate EstimateAttempt(
        BenchmarkAttemptTelemetry attempt,
        BenchmarkRateCard rateCard,
        int roundingDecimals = DefaultRoundingDecimals)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        var unreported = new HashSet<string>(StringComparer.Ordinal);
        var usage = attempt.Usage;
        if (usage is null || !usage.HasAnyReportedUsage)
        {
            missing.Add("missing_attempt_usage");
            return new BenchmarkAttemptCostEstimate(
                AttemptNumber: attempt.AttemptNumber,
                AppliedPricingTier: BenchmarkTelemetryVersions.UnknownValue,
                IsComplete: false,
                ExactEstimatedUsd: null,
                RoundedEstimatedUsd: null,
                UncachedInputUsd: null,
                CachedInputUsd: null,
                CacheCreationInputUsd: null,
                OutputUsd: null,
                ReasoningIncludedSubcomponentUsd: null,
                ReasoningSeparateUsd: null,
                MissingComponents: missing.Order(StringComparer.Ordinal).ToArray(),
                UnreportedSubcomponents: []);
        }

        string tier = "standard";
        decimal? effectiveInputRate = rateCard.InputUsdPerMillionTokens;
        decimal? effectiveOutputRate = rateCard.OutputUsdPerMillionTokens;
        decimal? effectiveCachedRate = rateCard.CachedInputUsdPerMillionTokens;
        decimal? effectiveCacheCreationRate = rateCard.CacheCreationInputUsdPerMillionTokens;

        if (!usage.InputTokens.HasValue)
        {
            missing.Add("missing_input_token_usage");
            if (rateCard.StandardTierMaxInputTokens.HasValue)
            {
                tier = BenchmarkTelemetryVersions.UnknownValue;
                effectiveOutputRate = null;
                missing.Add("missing_input_token_usage_for_tier");
            }
        }
        else if (rateCard.StandardTierMaxInputTokens is { } threshold &&
                 usage.InputTokens.Value > threshold)
        {
            tier = "long_context";
            effectiveInputRate = rateCard.LongContextInputUsdPerMillionTokens;
            effectiveOutputRate = rateCard.LongContextOutputUsdPerMillionTokens;
            effectiveCachedRate = rateCard.LongContextCachedInputUsdPerMillionTokens;
            effectiveCacheCreationRate = rateCard.LongContextCacheCreationInputUsdPerMillionTokens;
            if (!effectiveInputRate.HasValue || !effectiveOutputRate.HasValue)
            {
                missing.Add("missing_long_context_tier_rate");
            }
        }

        decimal? uncachedInputUsd = null;
        decimal? cachedInputUsd = null;
        decimal? cacheCreationUsd = null;

        if (usage.InputTokens.HasValue && effectiveInputRate.HasValue)
        {
            var cachedRead = usage.CachedInputTokens ?? 0;
            var cacheCreate = usage.CacheCreationInputTokens ?? 0;
            var hasCacheBreakdown = usage.UncachedInputTokens.HasValue ||
                usage.CachedInputTokens.HasValue ||
                usage.CacheCreationInputTokens.HasValue;

            if (!hasCacheBreakdown)
            {
                uncachedInputUsd = ConvertTokensToUsd(
                    usage.InputTokens.Value,
                    effectiveInputRate.Value,
                    rateCard.InferenceMultiplier);
                if (effectiveCachedRate.HasValue || effectiveCacheCreationRate.HasValue)
                {
                    unreported.Add("unreported_cache_token_breakdown");
                }
            }
            else
            {
                var uncachedTokens = usage.UncachedInputTokens
                    ?? Math.Max(0, usage.InputTokens.Value - cachedRead - cacheCreate);
                uncachedInputUsd = ConvertTokensToUsd(
                    uncachedTokens,
                    effectiveInputRate.Value,
                    rateCard.InferenceMultiplier);

                if (cachedRead > 0)
                {
                    if (effectiveCachedRate.HasValue)
                    {
                        cachedInputUsd = ConvertTokensToUsd(
                            cachedRead,
                            effectiveCachedRate.Value,
                            rateCard.InferenceMultiplier);
                    }
                    else
                    {
                        missing.Add("missing_cached_input_rate");
                    }
                }
                else if (usage.CachedInputTokens.HasValue)
                {
                    cachedInputUsd = 0m;
                }
                else if (effectiveCachedRate.HasValue)
                {
                    unreported.Add("unreported_cache_token_breakdown");
                }

                if (cacheCreate > 0)
                {
                    if (effectiveCacheCreationRate.HasValue)
                    {
                        cacheCreationUsd = ConvertTokensToUsd(
                            cacheCreate,
                            effectiveCacheCreationRate.Value,
                            rateCard.InferenceMultiplier);
                    }
                    else
                    {
                        missing.Add("missing_cache_creation_rate");
                    }
                }
                else if (usage.CacheCreationInputTokens.HasValue)
                {
                    cacheCreationUsd = 0m;
                }
            }
        }

        decimal? outputUsd = null;
        decimal? reasoningIncludedUsd = null;
        decimal? reasoningSeparateUsd = null;

        if (!usage.OutputTokens.HasValue)
        {
            missing.Add("missing_output_token_usage");
        }
        else if (effectiveOutputRate.HasValue)
        {
            outputUsd = ConvertTokensToUsd(
                usage.OutputTokens.Value,
                effectiveOutputRate.Value,
                rateCard.InferenceMultiplier);

            if (rateCard.ReasoningBillingMode == BenchmarkReasoningBillingMode.IncludedInOutputTokens)
            {
                if (usage.ReasoningOutputTokens is { } reasoningCount &&
                    reasoningCount <= usage.OutputTokens.Value)
                {
                    reasoningIncludedUsd = ConvertTokensToUsd(
                        reasoningCount,
                        effectiveOutputRate.Value,
                        rateCard.InferenceMultiplier);
                }
                else
                {
                    unreported.Add("unreported_reasoning_token_breakdown");
                }
            }
        }

        if (rateCard.ReasoningBillingMode == BenchmarkReasoningBillingMode.SeparateFromOutputTokens)
        {
            if (!usage.ReasoningOutputTokens.HasValue)
            {
                missing.Add("missing_reasoning_token_usage");
            }
            else if (!rateCard.ReasoningOutputUsdPerMillionTokens.HasValue)
            {
                missing.Add("missing_reasoning_output_rate");
            }
            else
            {
                reasoningSeparateUsd = ConvertTokensToUsd(
                    usage.ReasoningOutputTokens.Value,
                    rateCard.ReasoningOutputUsdPerMillionTokens.Value,
                    rateCard.InferenceMultiplier);
            }
        }

        var addends = new[] { uncachedInputUsd, cachedInputUsd, cacheCreationUsd, outputUsd, reasoningSeparateUsd }
            .Where(v => v.HasValue)
            .Select(v => v!.Value)
            .ToArray();

        decimal? exactTotal = addends.Length == 0
            ? null
            : Math.Round(addends.Sum(), ExactScaleDecimals, MidpointRounding.AwayFromZero);
        decimal? roundedTotal = exactTotal.HasValue
            ? Math.Round(exactTotal.Value, roundingDecimals, MidpointRounding.AwayFromZero)
            : null;

        var isComplete = missing.Count == 0 && exactTotal.HasValue;
        return new BenchmarkAttemptCostEstimate(
            AttemptNumber: attempt.AttemptNumber,
            AppliedPricingTier: tier,
            IsComplete: isComplete,
            ExactEstimatedUsd: exactTotal,
            RoundedEstimatedUsd: roundedTotal,
            UncachedInputUsd: RoundExact(uncachedInputUsd),
            CachedInputUsd: RoundExact(cachedInputUsd),
            CacheCreationInputUsd: RoundExact(cacheCreationUsd),
            OutputUsd: RoundExact(outputUsd),
            ReasoningIncludedSubcomponentUsd: RoundExact(reasoningIncludedUsd),
            ReasoningSeparateUsd: RoundExact(reasoningSeparateUsd),
            MissingComponents: missing.Order(StringComparer.Ordinal).ToArray(),
            UnreportedSubcomponents: unreported.Order(StringComparer.Ordinal).ToArray());
    }

    private static BenchmarkCaseCostEstimate EstimateCase(
        BenchmarkCaseTelemetry caseTelemetry,
        BenchmarkRateCard rateCard,
        int roundingDecimals)
    {
        if (caseTelemetry.Status == BenchmarkCaseExecutionStatus.Missing)
        {
            return new BenchmarkCaseCostEstimate(
                CaseId: caseTelemetry.CaseId,
                Workflow: caseTelemetry.Workflow,
                Status: BenchmarkCaseExecutionStatus.Missing,
                IsComplete: false,
                AttemptCount: 0,
                PricedAttemptCount: 0,
                UnpricedOrPartialAttemptCount: 0,
                LongContextAttemptCount: 0,
                ExactEstimatedUsd: null,
                RoundedEstimatedUsd: null,
                UncachedInputUsd: null,
                CachedInputUsd: null,
                CacheCreationInputUsd: null,
                OutputUsd: null,
                ReasoningIncludedSubcomponentUsd: null,
                ReasoningSeparateUsd: null,
                MissingComponents: ["missing_planned_cases"],
                UnreportedSubcomponents: [],
                Attempts: []);
        }

        if (caseTelemetry.Attempts.Count == 0)
        {
            var isConfirmedPreTransportRejection =
                caseTelemetry.Status == BenchmarkCaseExecutionStatus.Failed &&
                caseTelemetry.Diagnostics.Any(d => d.ValidationSubcode is
                    "input_limit_exceeded" or
                    "request_limit_exceeded" or
                    "request_budget_exhausted" or
                    "invalid_input");

            if (isConfirmedPreTransportRejection)
            {
                return new BenchmarkCaseCostEstimate(
                    CaseId: caseTelemetry.CaseId,
                    Workflow: caseTelemetry.Workflow,
                    Status: caseTelemetry.Status,
                    IsComplete: true,
                    AttemptCount: 0,
                    PricedAttemptCount: 0,
                    UnpricedOrPartialAttemptCount: 0,
                    LongContextAttemptCount: 0,
                    ExactEstimatedUsd: 0m,
                    RoundedEstimatedUsd: 0m,
                    UncachedInputUsd: 0m,
                    CachedInputUsd: null,
                    CacheCreationInputUsd: null,
                    OutputUsd: 0m,
                    ReasoningIncludedSubcomponentUsd: null,
                    ReasoningSeparateUsd: null,
                    MissingComponents: [],
                    UnreportedSubcomponents: [],
                    Attempts: []);
            }

            return new BenchmarkCaseCostEstimate(
                CaseId: caseTelemetry.CaseId,
                Workflow: caseTelemetry.Workflow,
                Status: caseTelemetry.Status,
                IsComplete: false,
                AttemptCount: 0,
                PricedAttemptCount: 0,
                UnpricedOrPartialAttemptCount: 0,
                LongContextAttemptCount: 0,
                ExactEstimatedUsd: null,
                RoundedEstimatedUsd: null,
                UncachedInputUsd: null,
                CachedInputUsd: null,
                CacheCreationInputUsd: null,
                OutputUsd: null,
                ReasoningIncludedSubcomponentUsd: null,
                ReasoningSeparateUsd: null,
                MissingComponents: ["missing_attempt_usage"],
                UnreportedSubcomponents: [],
                Attempts: []);
        }

        var attemptEstimates = caseTelemetry.Attempts
            .Select(a => EstimateAttempt(a, rateCard, roundingDecimals))
            .ToArray();

        var missing = attemptEstimates
            .SelectMany(a => a.MissingComponents)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var unreported = attemptEstimates
            .SelectMany(a => a.UnreportedSubcomponents)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var priced = attemptEstimates.Count(a => a.IsComplete);
        var unpriced = attemptEstimates.Length - priced;
        var longContext = attemptEstimates.Count(a => a.AppliedPricingTier == "long_context");
        var exactSum = SumDecimals(attemptEstimates.Select(a => a.ExactEstimatedUsd));
        var roundedSum = exactSum.HasValue
            ? Math.Round(exactSum.Value, roundingDecimals, MidpointRounding.AwayFromZero)
            : (decimal?)null;

        return new BenchmarkCaseCostEstimate(
            CaseId: caseTelemetry.CaseId,
            Workflow: caseTelemetry.Workflow,
            Status: caseTelemetry.Status,
            IsComplete: unpriced == 0 && missing.Length == 0 && exactSum.HasValue,
            AttemptCount: attemptEstimates.Length,
            PricedAttemptCount: priced,
            UnpricedOrPartialAttemptCount: unpriced,
            LongContextAttemptCount: longContext,
            ExactEstimatedUsd: exactSum,
            RoundedEstimatedUsd: roundedSum,
            UncachedInputUsd: SumDecimals(attemptEstimates.Select(a => a.UncachedInputUsd)),
            CachedInputUsd: SumDecimals(attemptEstimates.Select(a => a.CachedInputUsd)),
            CacheCreationInputUsd: SumDecimals(attemptEstimates.Select(a => a.CacheCreationInputUsd)),
            OutputUsd: SumDecimals(attemptEstimates.Select(a => a.OutputUsd)),
            ReasoningIncludedSubcomponentUsd: SumDecimals(attemptEstimates.Select(a => a.ReasoningIncludedSubcomponentUsd)),
            ReasoningSeparateUsd: SumDecimals(attemptEstimates.Select(a => a.ReasoningSeparateUsd)),
            MissingComponents: missing,
            UnreportedSubcomponents: unreported,
            Attempts: attemptEstimates);
    }

    private static BenchmarkWorkflowCostEstimate AggregateWorkflow(
        string workflow,
        string arm,
        IReadOnlyList<BenchmarkCaseCostEstimate> cases,
        int roundingDecimals)
    {
        var planned = cases.Count;
        var missingCases = cases.Count(c => c.Status == BenchmarkCaseExecutionStatus.Missing);
        var executed = planned - missingCases;
        var attempts = cases.SelectMany(c => c.Attempts).ToArray();
        var priced = attempts.Count(a => a.IsComplete);
        var unpriced = attempts.Length - priced;
        var longContext = attempts.Count(a => a.AppliedPricingTier == "long_context");
        var missing = cases.SelectMany(c => c.MissingComponents)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var unreported = cases.SelectMany(c => c.UnreportedSubcomponents)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var (exactTotal, roundedTotal) = AggregateCaseTotals(cases, roundingDecimals);
        var isComplete = missingCases == 0 && unpriced == 0 && missing.Length == 0;

        return new BenchmarkWorkflowCostEstimate(
            Workflow: workflow,
            Arm: arm,
            IsComplete: isComplete,
            PlannedCaseCount: planned,
            ExecutedCaseCount: executed,
            MissingCaseCount: missingCases,
            TotalAttempts: attempts.Length,
            PricedAttemptCount: priced,
            UnpricedOrPartialAttemptCount: unpriced,
            LongContextAttemptCount: longContext,
            ExactEstimatedUsd: exactTotal,
            RoundedEstimatedUsd: roundedTotal,
            UncachedInputUsd: SumDecimals(attempts.Select(a => a.UncachedInputUsd)),
            CachedInputUsd: SumDecimals(attempts.Select(a => a.CachedInputUsd)),
            CacheCreationInputUsd: SumDecimals(attempts.Select(a => a.CacheCreationInputUsd)),
            OutputUsd: SumDecimals(attempts.Select(a => a.OutputUsd)),
            ReasoningIncludedSubcomponentUsd: SumDecimals(attempts.Select(a => a.ReasoningIncludedSubcomponentUsd)),
            ReasoningSeparateUsd: SumDecimals(attempts.Select(a => a.ReasoningSeparateUsd)),
            MissingComponents: missing,
            UnreportedSubcomponents: unreported);
    }

    private static (decimal? ExactTotal, decimal? RoundedTotal) AggregateCaseTotals(
        IReadOnlyList<BenchmarkCaseCostEstimate> cases,
        int roundingDecimals)
    {
        var pricedCases = cases.Where(c => c.ExactEstimatedUsd.HasValue).Select(c => c.ExactEstimatedUsd!.Value).ToArray();
        if (pricedCases.Length == 0)
        {
            return (null, null);
        }

        var exact = Math.Round(pricedCases.Sum(), ExactScaleDecimals, MidpointRounding.AwayFromZero);
        var rounded = Math.Round(exact, roundingDecimals, MidpointRounding.AwayFromZero);
        return (exact, rounded);
    }

    private static BenchmarkRateMetadata ToMetadata(BenchmarkRateCard card) =>
        new(
            card.ProviderIdentifier,
            card.ModelIdentifier,
            card.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            card.SourceKind,
            card.SourceReference,
            card.InputUsdPerMillionTokens,
            card.OutputUsdPerMillionTokens,
            card.CachedInputUsdPerMillionTokens,
            card.CacheCreationInputUsdPerMillionTokens,
            card.ReasoningBillingMode,
            card.ReasoningOutputUsdPerMillionTokens,
            card.StandardTierMaxInputTokens,
            card.LongContextInputUsdPerMillionTokens,
            card.LongContextOutputUsdPerMillionTokens,
            card.InferenceMultiplier,
            card.LongContextCachedInputUsdPerMillionTokens,
            card.LongContextCacheCreationInputUsdPerMillionTokens);

    private static decimal ConvertTokensToUsd(int tokens, decimal usdPerMillionTokens, decimal multiplier) =>
        (tokens / TokensPerMillion) * usdPerMillionTokens * multiplier;

    private static decimal? RoundExact(decimal? value) =>
        value.HasValue
            ? Math.Round(value.Value, ExactScaleDecimals, MidpointRounding.AwayFromZero)
            : null;

    private static decimal? SumDecimals(IEnumerable<decimal?> values)
    {
        var present = values.Where(v => v.HasValue).Select(v => v!.Value).ToArray();
        return present.Length == 0
            ? null
            : Math.Round(present.Sum(), ExactScaleDecimals, MidpointRounding.AwayFromZero);
    }
}
