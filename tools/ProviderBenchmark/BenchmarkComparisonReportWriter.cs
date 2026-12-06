using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProviderBenchmark;

public static class BenchmarkTelemetrySerializer
{
    public const string LinePrefix = "telemetry_v2_1=";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly HashSet<string> AllowedPromptVersions = new(StringComparer.Ordinal)
    {
        "knowledge-extraction-v1",
        "knowledge-extraction-v1+luna-instructions-v1",
        "knowledge-extraction-v2",
        "knowledge-extraction-v2+luna-instructions-v1",
        "knowledge-extraction-v3",
        "retrieval-generation-v1",
        "retrieval-generation-v1+luna-instructions-v1",
        "retrieval-generation-v1+luna-minimal-context-v1",
        "retrieval-generation-v2",
        "retrieval-generation-v2+luna-instructions-v1",
        "retrieval-generation-v2+luna-minimal-context-v1",
        "retrieval-generation-v3",
        "answer-evaluation-v3",
        "answer-evaluation-v3+luna-instructions-v1",
        "answer-evaluation-v4",
        "answer-evaluation-v4+luna-instructions-v1",
        "answer-evaluation-v5"
    };

    private static readonly HashSet<string> AllowedDatasetVersions = new(StringComparer.Ordinal)
    {
        "synthetic-benchmark-v1",
        SyntheticExtractionBenchmarkV2.DatasetVersion,
        RetrievalGenerationBenchmarkV2.DatasetVersion,
        AnswerEvaluationBenchmarkV2.DatasetVersion,
        SyntheticProviderBenchmarkHoldoutV1.DatasetVersion
    };

    private static readonly HashSet<string> AllowedRubricVersions = new(StringComparer.Ordinal)
    {
        "blind-rubric-v1",
        SyntheticExtractionBenchmarkV2.RubricVersion,
        RetrievalGenerationBenchmarkV2.RubricVersion,
        AnswerEvaluationBenchmarkV2.RubricVersion,
        SyntheticProviderBenchmarkHoldoutV1.RubricVersion
    };

    private static readonly HashSet<string> AllowedSchemaNames = new(StringComparer.Ordinal)
    {
        "knowledge_extraction_v1",
        "knowledge_extraction_v3",
        "retrieval_generation_v1",
        "retrieval_generation_v3",
        "answer_evaluation_v3",
        "answer_evaluation_v5"
    };

    private static readonly HashSet<string> AllowedSchemaVersions = new(StringComparer.Ordinal)
    {
        "1.0",
        "1.2",
        "1.3",
        "1.4"
    };

    internal static readonly HashSet<string> AllowedValidatorNames = new(StringComparer.Ordinal)
    {
        "KnowledgeExtractionValidator",
        "RetrievalItemGenerationValidator",
        "AnswerEvaluationValidator"
    };

    private static readonly HashSet<string> AllowedDiagnosticCodes = new(StringComparer.Ordinal)
    {
        "provider_failure",
        "provider_timeout",
        "provider_unavailable",
        "provider_refusal",
        "provider_incomplete",
        "provider_request_failed",
        "response_limit_exceeded",
        "response_schema_decode_failure",
        "application_validation_failure",
        "evidence_provenance_failure",
        "semantic_key_disagreement",
        "adjudicated_scoring_concern"
    };

    private static readonly HashSet<string> AllowedValidationSubcodes = new(StringComparer.Ordinal)
    {
        "contract_violation",
        "unsupported_factual_claim",
        "input_limit_exceeded",
        "request_limit_exceeded",
        "request_budget_exhausted",
        "invalid_input"
    };

    private static readonly HashSet<string> AllowedSnapshotConsistencyStatuses = new(StringComparer.Ordinal)
    {
        "single_dated_snapshot",
        "multiple_dated_snapshots",
        "undated_identifier_only",
        "mixed_dated_and_unknown",
        BenchmarkTelemetryVersions.UnknownValue
    };

    public static string Serialize(BenchmarkRunTelemetry telemetry)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        var sanitized = Sanitize(telemetry);
        return JsonSerializer.Serialize(sanitized, JsonOptions);
    }

    public static void WriteLine(BenchmarkRunTelemetry telemetry, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteLine(LinePrefix + Serialize(telemetry));
    }

    public static bool TryDeserialize(string jsonOrPrefixedLine, out BenchmarkRunTelemetry? telemetry)
    {
        telemetry = null;
        if (string.IsNullOrWhiteSpace(jsonOrPrefixedLine))
        {
            return false;
        }

        var trimmed = jsonOrPrefixedLine.Trim();
        if (trimmed.StartsWith(LinePrefix, StringComparison.Ordinal))
        {
            trimmed = trimmed[LinePrefix.Length..];
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<BenchmarkRunTelemetry>(trimmed, JsonOptions);
            if (parsed is null)
            {
                return false;
            }

            telemetry = Sanitize(parsed);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool TryDeserializeStrict(string jsonOrPrefixedLine, out BenchmarkRunTelemetry? telemetry)
    {
        telemetry = null;
        if (string.IsNullOrWhiteSpace(jsonOrPrefixedLine))
        {
            return false;
        }

        var trimmed = jsonOrPrefixedLine.Trim().TrimStart('\uFEFF').TrimStart();
        if (trimmed.StartsWith(LinePrefix, StringComparison.Ordinal))
        {
            trimmed = trimmed[LinePrefix.Length..];
        }

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!root.TryGetProperty("telemetryVersion", out var versionProp) ||
                versionProp.ValueKind != JsonValueKind.String ||
                !string.Equals(versionProp.GetString(), BenchmarkTelemetryVersions.TelemetryVersion, StringComparison.Ordinal))
            {
                return false;
            }

            if (!root.TryGetProperty("benchmarkVersion", out var benchmarkVersionProp) ||
                benchmarkVersionProp.ValueKind != JsonValueKind.String ||
                benchmarkVersionProp.GetString() is not ("1" or "2"))
            {
                return false;
            }

            if (!root.TryGetProperty("arm", out var armProp) ||
                armProp.ValueKind != JsonValueKind.String ||
                !BenchmarkFingerprintCalculator.TryParseArm(armProp.GetString(), out _))
            {
                return false;
            }

            if (!root.TryGetProperty("repeatIndex", out var repeatProp) ||
                repeatProp.ValueKind != JsonValueKind.Number ||
                !repeatProp.TryGetInt32(out var repeatIndex) ||
                repeatIndex is < 1 or > 1_000)
            {
                return false;
            }

            if (!root.TryGetProperty("providerEnvelope", out var envelopeProp) ||
                envelopeProp.ValueKind != JsonValueKind.Object ||
                !envelopeProp.TryGetProperty("providerIdentifier", out var providerIdProp) ||
                providerIdProp.ValueKind != JsonValueKind.String ||
                !envelopeProp.TryGetProperty("requestedModel", out var requestedModelProp) ||
                requestedModelProp.ValueKind != JsonValueKind.String ||
                !BenchmarkProviderSelection.TryResolve(
                    providerIdProp.GetString(),
                    requestedModelProp.GetString(),
                    out _,
                    out _))
            {
                return false;
            }

            if (!root.TryGetProperty("workflows", out var workflowsProp) ||
                workflowsProp.ValueKind != JsonValueKind.Array ||
                !root.TryGetProperty("cases", out var casesProp) ||
                casesProp.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            var parsed = JsonSerializer.Deserialize<BenchmarkRunTelemetry>(trimmed, JsonOptions);
            if (parsed is null)
            {
                return false;
            }

            telemetry = Sanitize(parsed);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static BenchmarkRunTelemetry Sanitize(BenchmarkRunTelemetry telemetry)
    {
        var safeBenchmarkVersion = telemetry.BenchmarkVersion is "1" or "2"
            ? telemetry.BenchmarkVersion
            : "2";
        var safeArmString = SafeArm(telemetry.Arm);
        BenchmarkFingerprintCalculator.TryParseArm(safeArmString, out var parsedArm);
        var resolvedProvider = BenchmarkProviderSelection.TryResolve(
            telemetry.ProviderEnvelope?.ProviderIdentifier,
            telemetry.ProviderEnvelope?.RequestedModel,
            out var selection,
            out _)
                ? selection
                : BenchmarkProviderSelection.Default;

        var baseEnvelope = BenchmarkFingerprintCalculator.CreateProviderEnvelope(
            resolvedProvider,
            parsedArm,
            ClampInt(telemetry.ProviderEnvelope?.ExecutionBounds?.ExtractionMaxRequestsPerProcess, 1, 10_000, 30),
            ClampInt(telemetry.ProviderEnvelope?.ExecutionBounds?.RetrievalMaxRequestsPerProcess, 1, 10_000, 30),
            ClampInt(telemetry.ProviderEnvelope?.ExecutionBounds?.EvaluationMaxRequestsPerProcess, 1, 10_000, 60),
            ClampInt(telemetry.ProviderEnvelope?.ExecutionBounds?.CallDeadlineSeconds, 1, 60, 20));
        var rawBounds = telemetry.ProviderEnvelope?.ExecutionBounds;
        var canonicalEnvelope = rawBounds is null
            ? baseEnvelope
            : baseEnvelope with
            {
                ExecutionBounds = baseEnvelope.ExecutionBounds with
                {
                    MaximumInputBytesPerAttempt = ClampInt(
                        rawBounds.MaximumInputBytesPerAttempt, 1, 1_048_576, BenchmarkExecutionLimits.MaximumInputBytesPerAttempt),
                    MaximumRequestBytesPerAttempt = ClampInt(
                        rawBounds.MaximumRequestBytesPerAttempt, 1, 2_097_152, BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt),
                    MaximumResponseBytesPerAttempt = ClampInt(
                        rawBounds.MaximumResponseBytesPerAttempt, 1, 2_097_152, BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt),
                    MaximumOutputTokensPerAttempt = ClampInt(
                        rawBounds.MaximumOutputTokensPerAttempt, 1, 128_000, BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt),
                    MaximumRetriesPerCase = ClampInt(
                        rawBounds.MaximumRetriesPerCase, 0, 10, BenchmarkExecutionLimits.MaximumRetriesPerCase),
                    MaximumAttemptsPerCase = ClampInt(
                        rawBounds.MaximumAttemptsPerCase, 1, 11, BenchmarkExecutionLimits.MaximumAttemptsPerCase)
                }
            };

        var safeCases = (telemetry.Cases ?? [])
            .Select(c => SanitizeCase(c, resolvedProvider, safeArmString))
            .ToArray();

        var safeWorkflows = (telemetry.Workflows ?? [])
            .Select(w => SanitizeWorkflow(w, resolvedProvider, safeArmString, canonicalEnvelope))
            .ToArray();

        var planned = ClampInt(telemetry.PlannedCaseCount, 0, 10_000, safeCases.Length);
        var executed = ClampInt(telemetry.ExecutedCaseCount, 0, planned,
            safeCases.Count(c => c.Status != BenchmarkCaseExecutionStatus.Missing));
        var missing = Math.Max(0, planned - executed);

        return new BenchmarkRunTelemetry(
            TelemetryVersion: BenchmarkTelemetryVersions.TelemetryVersion,
            BenchmarkVersion: safeBenchmarkVersion,
            SourceRevision: BenchmarkFingerprintCalculator.ResolveSourceRevision(telemetry.SourceRevision),
            Arm: safeArmString,
            RepeatIndex: ClampInt(telemetry.RepeatIndex, 1, 1_000, 1),
            CellOrderIndex: telemetry.CellOrderIndex is >= 1 and <= 10_000 ? telemetry.CellOrderIndex : null,
            StartedAtUtc: telemetry.StartedAtUtc,
            CompletedAtUtc: telemetry.CompletedAtUtc,
            TotalDurationMs: SafeLatency(telemetry.TotalDurationMs),
            ProviderEnvelope: canonicalEnvelope,
            PlannedCaseCount: planned,
            ExecutedCaseCount: executed,
            MissingCaseCount: missing,
            TotalAttempts: ClampInt(telemetry.TotalAttempts, 0, 100_000, safeCases.Sum(c => c.AttemptCount)),
            TotalRetries: ClampInt(telemetry.TotalRetries, 0, 100_000, safeCases.Sum(c => c.RetryCount)),
            Usage: SanitizeAggregatedUsage(telemetry.Usage, planned, executed),
            Workflows: safeWorkflows,
            Cases: safeCases);
    }

    internal static string SafeWorkflow(string? workflow) =>
        workflow is "extraction" or "retrieval" or "evaluation"
            ? workflow
            : BenchmarkTelemetryVersions.UnknownValue;

    internal static string SafeArm(string? arm) =>
        arm is BenchmarkFingerprintCalculator.BaselineArm
            or LunaContextExperimentHandler.InstructionsVersion
            or LunaContextExperimentHandler.ReducedContextVersion
                ? arm
                : BenchmarkTelemetryVersions.UnknownValue;

    internal static string SafeHash(string? hash) =>
        BenchmarkFingerprintCalculator.IsSafeSha256Hex(hash)
            ? hash!
            : BenchmarkTelemetryVersions.UnknownValue;

    internal static double? SafeLatency(double? value) =>
        value.HasValue && double.IsFinite(value.Value) && value.Value is >= 0 and <= 3_600_000
            ? Math.Round(value.Value, 3, MidpointRounding.AwayFromZero)
            : null;

    internal static BenchmarkLatencyDistribution SanitizeLatencyDistribution(BenchmarkLatencyDistribution? dist)
    {
        if (dist is null || dist.SampleCount <= 0)
        {
            return new BenchmarkLatencyDistribution(
                SampleCount: 0,
                MissingCount: Math.Max(0, dist?.MissingCount ?? 0),
                MinMs: null,
                P50Ms: null,
                P90Ms: null,
                P95Ms: null,
                MaxMs: null,
                MeanMs: null,
                TotalMs: null);
        }

        return new BenchmarkLatencyDistribution(
            SampleCount: ClampInt(dist.SampleCount, 0, 100_000, 0),
            MissingCount: ClampInt(dist.MissingCount, 0, 100_000, 0),
            MinMs: SafeLatency(dist.MinMs),
            P50Ms: SafeLatency(dist.P50Ms),
            P90Ms: SafeLatency(dist.P90Ms),
            P95Ms: SafeLatency(dist.P95Ms),
            MaxMs: SafeLatency(dist.MaxMs),
            MeanMs: SafeLatency(dist.MeanMs),
            TotalMs: SafeLatency(dist.TotalMs));
    }

    internal static BenchmarkAggregatedTokenUsage SanitizeAggregatedUsage(
        BenchmarkAggregatedTokenUsage? usage,
        int fallbackPlannedCases,
        int fallbackExecutedCases)
    {
        if (usage is null)
        {
            return BenchmarkRunTelemetryFactory.AggregateAttempts([], fallbackPlannedCases, fallbackExecutedCases);
        }

        var status = Enum.IsDefined(usage.CompletenessStatus)
            ? usage.CompletenessStatus
            : BenchmarkUsageCompleteness.UnknownNoUsageReported;
        var planned = ClampInt(usage.PlannedCases, 0, 100_000, fallbackPlannedCases);
        var executed = ClampInt(usage.ExecutedCases, 0, planned, fallbackExecutedCases);
        var missing = Math.Max(0, planned - executed);
        var totalAttempts = ClampInt(usage.TotalAttempts, 0, 100_000, 0);
        var completeAttempts = ClampInt(usage.AttemptsWithCompleteCoreUsage, 0, totalAttempts, 0);
        var missingAttempts = Math.Max(0, totalAttempts - completeAttempts);

        var input = SafeSumTokenCount(usage.InputTokens);
        var uncached = SafeSumTokenCount(usage.UncachedInputTokens);
        var cached = SafeSumTokenCount(usage.CachedInputTokens);
        var cacheCreate = SafeSumTokenCount(usage.CacheCreationInputTokens);
        var output = SafeSumTokenCount(usage.OutputTokens);
        var reasoning = SafeSumTokenCount(usage.ReasoningOutputTokens);
        var total = input.HasValue && output.HasValue && (long)input.Value + output.Value <= 2_000_000_000L
            ? input.Value + output.Value
            : (int?)null;

        return new BenchmarkAggregatedTokenUsage(
            CompletenessStatus: status,
            IsComplete: usage.IsComplete && missing == 0 && missingAttempts == 0 && status == BenchmarkUsageCompleteness.Complete,
            PlannedCases: planned,
            ExecutedCases: executed,
            MissingCases: missing,
            TotalAttempts: totalAttempts,
            AttemptsWithCompleteCoreUsage: completeAttempts,
            AttemptsMissingCoreUsage: missingAttempts,
            InputTokens: input,
            InputTokensReportedAttempts: input.HasValue ? ClampInt(usage.InputTokensReportedAttempts, 0, totalAttempts, 0) : 0,
            UncachedInputTokens: uncached,
            UncachedInputTokensReportedAttempts: uncached.HasValue ? ClampInt(usage.UncachedInputTokensReportedAttempts, 0, totalAttempts, 0) : 0,
            CachedInputTokens: cached,
            CachedInputTokensReportedAttempts: cached.HasValue ? ClampInt(usage.CachedInputTokensReportedAttempts, 0, totalAttempts, 0) : 0,
            CacheCreationInputTokens: cacheCreate,
            CacheCreationInputTokensReportedAttempts: cacheCreate.HasValue ? ClampInt(usage.CacheCreationInputTokensReportedAttempts, 0, totalAttempts, 0) : 0,
            OutputTokens: output,
            OutputTokensReportedAttempts: output.HasValue ? ClampInt(usage.OutputTokensReportedAttempts, 0, totalAttempts, 0) : 0,
            ReasoningOutputTokens: reasoning,
            ReasoningOutputTokensReportedAttempts: reasoning.HasValue ? ClampInt(usage.ReasoningOutputTokensReportedAttempts, 0, totalAttempts, 0) : 0,
            TotalTokens: total);
    }

    private static BenchmarkCaseTelemetry SanitizeCase(
        BenchmarkCaseTelemetry c,
        BenchmarkProviderSelection provider,
        string fallbackArm)
    {
        var safeCaseId = BenchmarkFingerprintCalculator.IsKnownSafeCaseId(c.CaseId)
            ? c.CaseId
            : BenchmarkTelemetryVersions.UnknownValue;
        var safeWf = SafeWorkflow(c.Workflow);
        var safeStatus = Enum.IsDefined(c.Status) ? c.Status : BenchmarkCaseExecutionStatus.Failed;
        var (returnedModel, snapshot, snapshotStatus) =
            BenchmarkFingerprintCalculator.ClassifyModelSnapshot(c.ReturnedModel, provider.ModelIdentifier);
        if (c.SnapshotStatus == BenchmarkSnapshotStatus.DatedSnapshot &&
            snapshotStatus != BenchmarkSnapshotStatus.DatedSnapshot)
        {
            var (_, explicitSnap, explicitStatus) =
                BenchmarkFingerprintCalculator.ClassifyModelSnapshot(c.ModelSnapshot, provider.ModelIdentifier);
            if (explicitStatus == BenchmarkSnapshotStatus.DatedSnapshot)
            {
                snapshot = explicitSnap;
                snapshotStatus = explicitStatus;
            }
        }

        var safeAttempts = (c.Attempts ?? [])
            .Take(BenchmarkExecutionLimits.MaximumAttemptsPerCase)
            .Select((a, idx) => SanitizeAttempt(a, idx + 1, provider))
            .ToArray();

        var attemptCount = safeStatus == BenchmarkCaseExecutionStatus.Missing
            ? 0
            : Math.Clamp(c.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase);
        var retryCount = Math.Max(0, attemptCount - 1);

        var safeClassifications = (c.FailureClassifications ?? [])
            .Where(Enum.IsDefined)
            .Distinct()
            .Order()
            .ToArray();
        var safeCodes = (c.V2ResultCodes ?? [])
            .Where(Enum.IsDefined)
            .Distinct()
            .Order()
            .ToArray();
        var safeDiagnostics = (c.Diagnostics ?? [])
            .Where(IsSafeDiagnostic)
            .ToArray();
        var safeValidationSubcodes = safeStatus == BenchmarkCaseExecutionStatus.Failed &&
            c.ValidationSubcodes is { Count: > 0 }
                ? c.ValidationSubcodes
                    .Where(Enum.IsDefined)
                    .Distinct()
                    .Order()
                    .ToArray()
                : null;
        if (safeValidationSubcodes is { Length: 0 })
        {
            safeValidationSubcodes = null;
        }

        return new BenchmarkCaseTelemetry(
            CaseId: safeCaseId,
            Workflow: safeWf,
            Arm: SafeArm(c.Arm) == BenchmarkTelemetryVersions.UnknownValue ? fallbackArm : SafeArm(c.Arm),
            RepeatIndex: ClampInt(c.RepeatIndex, 1, 1_000, 1),
            CaseOrderIndex: c.CaseOrderIndex is >= 1 and <= 10_000 ? c.CaseOrderIndex : null,
            Status: safeStatus,
            RequestedProvider: provider.ProviderIdentifier,
            RequestedModel: provider.ModelIdentifier,
            ReturnedModel: returnedModel,
            ModelSnapshot: snapshot,
            SnapshotStatus: snapshotStatus,
            DatasetHash: SafeHash(c.DatasetHash),
            RubricHash: SafeHash(c.RubricHash),
            ScorerHash: SafeHash(c.ScorerHash),
            PromptVersion: AllowedPromptVersions.Contains(c.PromptVersion)
                ? c.PromptVersion
                : BenchmarkTelemetryVersions.UnknownValue,
            PromptHash: SafeHash(c.PromptHash),
            SchemaVersion: AllowedSchemaVersions.Contains(c.SchemaVersion)
                ? c.SchemaVersion
                : BenchmarkTelemetryVersions.UnknownValue,
            CanonicalSchemaHash: SafeHash(c.CanonicalSchemaHash),
            ProviderSchemaHash: SafeHash(c.ProviderSchemaHash),
            ContextHash: SafeHash(c.ContextHash),
            StartedAtUtc: c.StartedAtUtc,
            CompletedAtUtc: c.CompletedAtUtc,
            TotalLatencyMs: SafeLatency(c.TotalLatencyMs),
            AttemptCount: attemptCount,
            RetryCount: retryCount,
            SucceededAfterRetry: safeStatus == BenchmarkCaseExecutionStatus.Passed && retryCount > 0,
            FailedAfterRetries: safeStatus == BenchmarkCaseExecutionStatus.Failed && retryCount > 0,
            FailureClassifications: safeClassifications,
            V2ResultCodes: safeCodes,
            Diagnostics: safeDiagnostics,
            Usage: SanitizeAggregatedUsage(
                c.Usage,
                fallbackPlannedCases: 1,
                fallbackExecutedCases: safeStatus == BenchmarkCaseExecutionStatus.Missing ? 0 : 1),
            Attempts: safeAttempts,
            ValidationSubcodes: safeValidationSubcodes);
    }

    private static BenchmarkAttemptTelemetry SanitizeAttempt(
        BenchmarkAttemptTelemetry a,
        int fallbackAttemptNumber,
        BenchmarkProviderSelection provider)
    {
        var num = ClampInt(a.AttemptNumber, 1, BenchmarkExecutionLimits.MaximumAttemptsPerCase, fallbackAttemptNumber);
        var (returnedModel, snapshot, snapshotStatus) =
            BenchmarkFingerprintCalculator.ClassifyModelSnapshot(a.ReturnedModel, provider.ModelIdentifier);
        var outcome = Enum.IsDefined(a.Outcome) ? a.Outcome : BenchmarkAttemptOutcome.ProviderRequestFailed;
        var diagCode = a.DiagnosticCode is not null && AllowedDiagnosticCodes.Contains(a.DiagnosticCode)
            ? a.DiagnosticCode
            : null;
        var statusCode = a.HttpStatusCode is >= 100 and <= 599 ? a.HttpStatusCode : null;

        return new BenchmarkAttemptTelemetry(
            AttemptNumber: num,
            IsRetry: num > 1,
            RetriedAfterAttempt: a.RetriedAfterAttempt,
            RequestedProvider: provider.ProviderIdentifier,
            RequestedModel: provider.ModelIdentifier,
            ReturnedModel: returnedModel,
            ModelSnapshot: snapshot,
            SnapshotStatus: snapshotStatus,
            StartedAtUtc: a.StartedAtUtc,
            CompletedAtUtc: a.CompletedAtUtc,
            LatencyMs: SafeLatency(a.LatencyMs),
            HttpStatusCode: statusCode,
            Outcome: outcome,
            DiagnosticCode: diagCode,
            Usage: SanitizeDetailedUsage(a.Usage),
            WirePromptHash: a.WirePromptHash is not null ? SafeHash(a.WirePromptHash) : null,
            WireSchemaHash: a.WireSchemaHash is not null ? SafeHash(a.WireSchemaHash) : null,
            NormalizedContextHash: a.NormalizedContextHash is not null ? SafeHash(a.NormalizedContextHash) : null);
    }

    private static BenchmarkWorkflowTelemetrySummary SanitizeWorkflow(
        BenchmarkWorkflowTelemetrySummary w,
        BenchmarkProviderSelection provider,
        string fallbackArm,
        BenchmarkProviderEnvelopeDescriptor canonicalProviderEnvelope)
    {
        var safeWf = SafeWorkflow(w.Workflow);
        var canonicalWfEnv = canonicalProviderEnvelope.Workflows.FirstOrDefault(e => e.Workflow == safeWf)
            ?? canonicalProviderEnvelope.Workflows[0];

        var safeReturnedModels = (w.ReturnedModels ?? [])
            .Select(m => BenchmarkFingerprintCalculator.ClassifyModelSnapshot(m, provider.ModelIdentifier).ReturnedModel)
            .Where(m => m != BenchmarkTelemetryVersions.UnknownValue)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (safeReturnedModels.Length == 0)
        {
            safeReturnedModels = [BenchmarkTelemetryVersions.UnknownValue];
        }

        var safeSnapshots = (w.ModelSnapshots ?? [])
            .Select(s => BenchmarkFingerprintCalculator.ClassifyModelSnapshot(s, provider.ModelIdentifier))
            .Where(s => s.Status == BenchmarkSnapshotStatus.DatedSnapshot)
            .Select(s => s.ModelSnapshot)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var planned = ClampInt(w.PlannedCaseCount, 0, 10_000, 0);
        var executed = ClampInt(w.ExecutedCaseCount, 0, planned, 0);
        var missing = Math.Max(0, planned - executed);
        var passed = ClampInt(w.PassedCaseCount, 0, executed, 0);
        var failed = Math.Max(0, executed - passed);

        return new BenchmarkWorkflowTelemetrySummary(
            Workflow: safeWf,
            Arm: SafeArm(w.Arm) == BenchmarkTelemetryVersions.UnknownValue ? fallbackArm : SafeArm(w.Arm),
            RequestedProvider: provider.ProviderIdentifier,
            RequestedModel: provider.ModelIdentifier,
            ReturnedModels: safeReturnedModels,
            ModelSnapshots: safeSnapshots,
            SnapshotConsistencyStatus: AllowedSnapshotConsistencyStatuses.Contains(w.SnapshotConsistencyStatus)
                ? w.SnapshotConsistencyStatus
                : BenchmarkTelemetryVersions.UnknownValue,
            DatasetVersion: AllowedDatasetVersions.Contains(w.DatasetVersion)
                ? w.DatasetVersion
                : BenchmarkTelemetryVersions.UnknownValue,
            RubricVersion: AllowedRubricVersions.Contains(w.RubricVersion)
                ? w.RubricVersion
                : BenchmarkTelemetryVersions.UnknownValue,
            DatasetHash: SafeHash(w.DatasetHash),
            RubricHash: SafeHash(w.RubricHash),
            ScorerHash: SafeHash(w.ScorerHash),
            PromptVersion: AllowedPromptVersions.Contains(w.PromptVersion)
                ? w.PromptVersion
                : BenchmarkTelemetryVersions.UnknownValue,
            PromptHash: SafeHash(w.PromptHash),
            SchemaName: AllowedSchemaNames.Contains(w.SchemaName)
                ? w.SchemaName
                : canonicalWfEnv.SchemaName,
            SchemaVersion: AllowedSchemaVersions.Contains(w.SchemaVersion)
                ? w.SchemaVersion
                : canonicalWfEnv.SchemaVersion,
            CanonicalSchemaHash: SafeHash(w.CanonicalSchemaHash),
            ProviderSchemaHash: SafeHash(w.ProviderSchemaHash),
            AggregateContextHash: SafeHash(w.AggregateContextHash),
            Envelope: canonicalWfEnv,
            PlannedCaseCount: planned,
            ExecutedCaseCount: executed,
            MissingCaseCount: missing,
            CompletedWithoutProviderFailureCount: ClampInt(w.CompletedWithoutProviderFailureCount, 0, executed, 0),
            PassedCaseCount: passed,
            FailedCaseCount: failed,
            PassRateOverExecuted: executed == 0 ? null : Math.Round((double)passed / executed, 6, MidpointRounding.AwayFromZero),
            PassRateOverPlanned: planned == 0 ? null : Math.Round((double)passed / planned, 6, MidpointRounding.AwayFromZero),
            TotalAttempts: ClampInt(w.TotalAttempts, 0, 100_000, 0),
            TotalRetries: ClampInt(w.TotalRetries, 0, 100_000, 0),
            CasesWithRetries: ClampInt(w.CasesWithRetries, 0, executed, 0),
            CasesSucceededAfterRetry: ClampInt(w.CasesSucceededAfterRetry, 0, executed, 0),
            CasesFailedAfterRetries: ClampInt(w.CasesFailedAfterRetries, 0, executed, 0),
            ValidationFailureCount: ClampInt(w.ValidationFailureCount, 0, executed, 0),
            ResponseDecodeFailureCount: ClampInt(w.ResponseDecodeFailureCount, 0, executed, 0),
            ProvenanceFailureCount: ClampInt(w.ProvenanceFailureCount, 0, executed, 0),
            ProviderFailureCount: ClampInt(w.ProviderFailureCount, 0, executed, 0),
            RefusalFailureCount: ClampInt(w.RefusalFailureCount, 0, executed, 0),
            TimeoutFailureCount: ClampInt(w.TimeoutFailureCount, 0, executed, 0),
            ScorerFailureCount: ClampInt(w.ScorerFailureCount, 0, executed, 0),
            RubricOrAdjudicationFailureCount: ClampInt(w.RubricOrAdjudicationFailureCount, 0, executed, 0),
            CaseLatency: SanitizeLatencyDistribution(w.CaseLatency),
            AttemptLatency: SanitizeLatencyDistribution(w.AttemptLatency),
            Usage: SanitizeAggregatedUsage(w.Usage, planned, executed));
    }

    private static BenchmarkDetailedTokenUsage? SanitizeDetailedUsage(BenchmarkDetailedTokenUsage? usage)
    {
        if (usage is null)
        {
            return null;
        }

        var input = SafeAttemptTokenCount(usage.InputTokens);
        var uncached = SafeAttemptTokenCount(usage.UncachedInputTokens);
        var cached = SafeAttemptTokenCount(usage.CachedInputTokens);
        var cacheCreate = SafeAttemptTokenCount(usage.CacheCreationInputTokens);
        var output = SafeAttemptTokenCount(usage.OutputTokens);
        var reasoning = SafeAttemptTokenCount(usage.ReasoningOutputTokens);
        var total = input.HasValue && output.HasValue && (long)input.Value + output.Value <= 20_000_000
            ? input.Value + output.Value
            : (int?)null;

        var result = new BenchmarkDetailedTokenUsage(input, uncached, cached, cacheCreate, output, reasoning, total);
        return result.HasAnyReportedUsage ? result : null;
    }

    private static bool IsSafeDiagnostic(BenchmarkDiagnostic? diagnostic) =>
        diagnostic is not null &&
        diagnostic.Version == BenchmarkDiagnosticFactory.CurrentVersion &&
        Enum.IsDefined(diagnostic.Stage) &&
        Enum.IsDefined(diagnostic.Category) &&
        AllowedDiagnosticCodes.Contains(diagnostic.Code) &&
        (diagnostic.ValidationSubcode is null || AllowedValidationSubcodes.Contains(diagnostic.ValidationSubcode));

    private static int? SafeAttemptTokenCount(int? value) =>
        value is >= 0 and <= 10_000_000 ? value : null;

    private static int? SafeSumTokenCount(int? value) =>
        value is >= 0 and <= 1_000_000_000 ? value : null;

    private static int ClampInt(int? value, int min, int max, int fallback) =>
        value.HasValue ? Math.Clamp(value.Value, min, max) : fallback;
}

public static class BenchmarkComparisonReportWriter
{
    public const string ComparisonLinePrefix = "comparison_v1=";
    public const string EstimatedCostLinePrefix = "estimated_cost_v1=";

    public static void Write(BenchmarkComparisonReport report, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(writer);

        var sanitized = Sanitize(report);
        writer.WriteLine(ComparisonLinePrefix + JsonSerializer.Serialize(sanitized, BenchmarkTelemetrySerializer.JsonOptions));

        foreach (var arm in sanitized.Arms)
        {
            foreach (var wf in arm.Workflows)
            {
                var meanStr = wf.Statistics.CaseWeightedMeanDifference.HasValue
                    ? wf.Statistics.CaseWeightedMeanDifference.Value.ToString("0.######", CultureInfo.InvariantCulture)
                    : BenchmarkTelemetryVersions.UnknownValue;
                writer.WriteLine(
                    $"comparison_workflow_v1 arm={arm.Arm} workflow={wf.Workflow} " +
                    $"left={wf.Left.PassedCases}/{wf.Left.ExecutedCases} " +
                    $"right={wf.Right.PassedCases}/{wf.Right.ExecutedCases} " +
                    $"complete_pairs={wf.Statistics.CompletePairs}/{wf.Statistics.PlannedPairs} " +
                    $"missing_pairs={wf.Statistics.MissingPairs} " +
                    $"wins={wf.WinTieLoss.LeftWins} ties={wf.WinTieLoss.Ties} losses={wf.WinTieLoss.RightWins} " +
                    $"mean_diff={meanStr} decision={wf.Statistics.ScreeningDecision}");
            }
        }

        if (sanitized.EstimatedCosts is not null)
        {
            writer.WriteLine(
                EstimatedCostLinePrefix +
                JsonSerializer.Serialize(sanitized.EstimatedCosts, BenchmarkTelemetrySerializer.JsonOptions));
        }
    }

    private static readonly HashSet<string> AllowedComparisonClassifications = new(StringComparer.Ordinal)
    {
        "provider_plus_envelope_workflow_comparison",
        "matched_same_envelope_comparison",
        "unmatched_incompatible_runs"
    };

    private static readonly HashSet<string> AllowedParityMismatchCodes = new(StringComparer.Ordinal)
    {
        "missing_provider_runs",
        "no_shared_arms",
        "benchmark_version_mismatch",
        "provider_identity_mismatch",
        "execution_bounds_mismatch",
        "missing_workflow_extraction",
        "missing_workflow_retrieval",
        "missing_workflow_evaluation",
        "dataset_hash_mismatch",
        "rubric_hash_mismatch",
        "scorer_hash_mismatch",
        "canonical_schema_hash_mismatch",
        "provider_schema_hash_mismatch",
        "prompt_hash_mismatch",
        "context_hash_mismatch"
    };

    private static readonly HashSet<string> AllowedMissingMetadataCodes = new(StringComparer.Ordinal)
    {
        "left_region_unknown",
        "right_region_unknown",
        "left_dated_snapshot_unknown",
        "right_dated_snapshot_unknown",
        "left_multiple_dated_snapshots",
        "right_multiple_dated_snapshots",
        "left_source_revision_unknown",
        "right_source_revision_unknown",
        "source_revision_differs_between_runs",
        "left_token_usage_incomplete",
        "right_token_usage_incomplete",
        "left_reasoning_tokens_unreported",
        "right_reasoning_tokens_unreported",
        "left_cache_tokens_unreported",
        "right_cache_tokens_unreported"
    };

    private static readonly HashSet<string> AllowedScreeningDecisions = new(StringComparer.Ordinal)
    {
        "meets_screening_criterion",
        "meets_all_preregistered_screening_criteria",
        "inconclusive",
        "inconclusive_margins_not_preregistered",
        "inconclusive_unmatched_runs"
    };

    private static readonly HashSet<string> AllowedCostMissingComponentCodes = new(StringComparer.Ordinal)
    {
        "missing_rate_card",
        "no_runs_supplied",
        "missing_planned_cases",
        "missing_attempt_usage",
        "missing_input_token_usage",
        "missing_input_token_usage_for_tier",
        "missing_output_token_usage",
        "missing_cached_input_rate",
        "missing_cache_creation_rate",
        "missing_long_context_tier_rate",
        "missing_reasoning_token_usage",
        "missing_reasoning_output_rate"
    };

    private static readonly HashSet<string> AllowedCostUnreportedCodes = new(StringComparer.Ordinal)
    {
        "unreported_cache_token_breakdown",
        "unreported_reasoning_token_breakdown"
    };

    private static readonly HashSet<string> AllowedSettingNames = new(StringComparer.Ordinal)
    {
        "providerIdentifier",
        "requestedModel",
        "schemaEnvelopeMode",
        "endpoint",
        "apiSurface",
        "apiVersion",
        "requestWrapper",
        "storeSettingStatus",
        "temperatureStatus",
        "reasoningOrThinkingSetting",
        "outputTokenParameter",
        "outputTokenSemantics"
    };

    private static readonly HashSet<string> AllowedSettingValues = new(StringComparer.Ordinal)
    {
        "openai",
        "anthropic",
        "gpt-6-luna",
        "claude-haiku-5-5",
        "canonical-strict",
        AnthropicBenchmarkSchemaAdapter.EnvelopeMode,
        "https://api.openai.com/v1/responses",
        "https://api.anthropic.com/v1/messages",
        "openai-responses",
        "anthropic-messages",
        "unversioned-v1",
        AnthropicBenchmarkTransport.ApiVersion,
        "responses-input-system-user-strict-json-schema",
        "messages-top-level-system-user-output-config-json-schema",
        "explicit_false",
        "unsupported_by_api",
        "provider_default_omitted",
        "unsupported_in_api_version_2026_10_21",
        "provider_default_adaptive_thinking_medium",
        "max_output_tokens",
        "max_tokens",
        "includes_output_and_reasoning_tokens_capped_at_2048",
        "includes_adaptive_thinking_and_text_tokens_capped_at_2048"
    };

    private static readonly HashSet<string> AllowedSettingClassifications = new(StringComparer.Ordinal)
    {
        "provider_identity",
        "model_identity",
        "option_a_schema_envelope_adaptation",
        "provider_api_surface",
        "message_wrapper",
        "retention_api_parameter",
        "provider_default_sampling",
        "provider_default_reasoning_or_thinking",
        "output_token_envelope",
        "output_token_semantics"
    };

    public static BenchmarkComparisonReport Sanitize(BenchmarkComparisonReport report)
    {
        var leftSafe = SanitizeParticipant(report.LeftProvider);
        var rightSafe = SanitizeParticipant(report.RightProvider);
        var safeParity = SanitizeEnvelopeAndParity(report.EnvelopeAndParity);

        var safeArms = (report.Arms ?? [])
            .Select(arm => arm with
            {
                Arm = BenchmarkTelemetrySerializer.SafeArm(arm.Arm),
                ArmScreeningStatus = AllowedScreeningDecisions.Contains(arm.ArmScreeningStatus)
                    ? arm.ArmScreeningStatus
                    : "inconclusive",
                Workflows = (arm.Workflows ?? []).Select(wf => wf with
                {
                    Workflow = BenchmarkTelemetrySerializer.SafeWorkflow(wf.Workflow),
                    Arm = BenchmarkTelemetrySerializer.SafeArm(wf.Arm),
                    Left = SanitizeSideAggregate(wf.Left),
                    Right = SanitizeSideAggregate(wf.Right),
                    Statistics = wf.Statistics with
                    {
                        ScreeningDecision = AllowedScreeningDecisions.Contains(wf.Statistics.ScreeningDecision)
                            ? wf.Statistics.ScreeningDecision
                            : "inconclusive",
                        CaseWeightedMeanDifference = SafeSignedMetric(wf.Statistics.CaseWeightedMeanDifference),
                        WorstCaseMissingLowerBound = SafeSignedMetric(wf.Statistics.WorstCaseMissingLowerBound) ?? -1.0,
                        WorstCaseMissingUpperBound = SafeSignedMetric(wf.Statistics.WorstCaseMissingUpperBound) ?? 1.0,
                        PreRegisteredThreshold = SafeSignedMetric(wf.Statistics.PreRegisteredThreshold),
                        CaseMeans = (wf.Statistics.CaseMeans ?? []).Select(cm => cm with
                        {
                            CaseId = BenchmarkFingerprintCalculator.IsKnownSafeCaseId(cm.CaseId)
                                ? cm.CaseId
                                : BenchmarkTelemetryVersions.UnknownValue,
                            MeanPassDifference = SafeSignedMetric(cm.MeanPassDifference)
                        }).ToArray(),
                        PerRepeatIntervals = (wf.Statistics.PerRepeatIntervals ?? []).Select(r => r with
                        {
                            PointDifference = SafeSignedMetric(r.PointDifference),
                            ConservativeLower95 = SafeSignedMetric(r.ConservativeLower95),
                            ConservativeUpper95 = SafeSignedMetric(r.ConservativeUpper95),
                            WorstCaseMissingConservativeLower95 = SafeSignedMetric(r.WorstCaseMissingConservativeLower95) ?? -1.0
                        }).ToArray(),
                        CaseClusterBootstrap95 = wf.Statistics.CaseClusterBootstrap95 is { } boot
                            ? boot with
                            {
                                Lower95 = SafeSignedMetric(boot.Lower95) ?? -1.0,
                                Upper95 = SafeSignedMetric(boot.Upper95) ?? 1.0
                            }
                            : null
                    },
                    PairedCases = (wf.PairedCases ?? []).Select(pc => pc with
                    {
                        CaseId = BenchmarkFingerprintCalculator.IsKnownSafeCaseId(pc.CaseId)
                            ? pc.CaseId
                            : BenchmarkTelemetryVersions.UnknownValue,
                        Workflow = BenchmarkTelemetrySerializer.SafeWorkflow(pc.Workflow),
                        Arm = BenchmarkTelemetrySerializer.SafeArm(pc.Arm),
                        LeftFailureClassifications = (pc.LeftFailureClassifications ?? []).Where(Enum.IsDefined).ToArray(),
                        RightFailureClassifications = (pc.RightFailureClassifications ?? []).Where(Enum.IsDefined).ToArray(),
                        LeftV2ResultCodes = (pc.LeftV2ResultCodes ?? []).Where(Enum.IsDefined).ToArray(),
                        RightV2ResultCodes = (pc.RightV2ResultCodes ?? []).Where(Enum.IsDefined).ToArray(),
                        LeftTotalLatencyMs = BenchmarkTelemetrySerializer.SafeLatency(pc.LeftTotalLatencyMs),
                        RightTotalLatencyMs = BenchmarkTelemetrySerializer.SafeLatency(pc.RightTotalLatencyMs),
                        LatencyDifferenceMs = SafeLatencyDiff(pc.LatencyDifferenceMs),
                        LeftUsage = BenchmarkTelemetrySerializer.SanitizeAggregatedUsage(pc.LeftUsage, 1, pc.LeftStatus == BenchmarkCaseExecutionStatus.Missing ? 0 : 1),
                        RightUsage = BenchmarkTelemetrySerializer.SanitizeAggregatedUsage(pc.RightUsage, 1, pc.RightStatus == BenchmarkCaseExecutionStatus.Missing ? 0 : 1)
                    }).ToArray()
                }).ToArray()
            }).ToArray();

        var safeContrasts = (report.ExploratoryWithinProviderContrasts ?? [])
            .Select(c =>
            {
                var resolved = BenchmarkProviderSelection.TryResolve(c.ProviderIdentifier, c.RequestedModel, out var sel, out _)
                    ? sel
                    : BenchmarkProviderSelection.Default;
                return c with
                {
                    ProviderIdentifier = resolved.ProviderIdentifier,
                    RequestedModel = resolved.ModelIdentifier,
                    CandidateArm = BenchmarkTelemetrySerializer.SafeArm(c.CandidateArm),
                    BaselineArm = BenchmarkTelemetrySerializer.SafeArm(c.BaselineArm),
                    Workflow = BenchmarkTelemetrySerializer.SafeWorkflow(c.Workflow),
                    IsExploratoryWithinProviderContrast = true,
                    CaseWeightedMeanDifference = SafeSignedMetric(c.CaseWeightedMeanDifference),
                    WorstCaseMissingLowerBound = SafeSignedMetric(c.WorstCaseMissingLowerBound) ?? -1.0,
                    WorstCaseMissingUpperBound = SafeSignedMetric(c.WorstCaseMissingUpperBound) ?? 1.0
                };
            }).ToArray();

        var safeCosts = report.EstimatedCosts is null
            ? null
            : SanitizeEstimatedCosts(report.EstimatedCosts);

        return report with
        {
            ComparisonVersion = BenchmarkTelemetryVersions.ComparisonVersion,
            ProtocolVersion = BenchmarkComparisonEngine.ProtocolVersion,
            BenchmarkVersion = report.BenchmarkVersion is "1" or "2" ? report.BenchmarkVersion : "2",
            LeftProvider = leftSafe,
            RightProvider = rightSafe,
            EnvelopeAndParity = safeParity,
            Arms = safeArms,
            ExploratoryWithinProviderContrasts = safeContrasts,
            EstimatedCosts = safeCosts
        };
    }

    private static BenchmarkEnvelopeAndParitySummary SanitizeEnvelopeAndParity(
        BenchmarkEnvelopeAndParitySummary parity)
    {
        var safeClassification = AllowedComparisonClassifications.Contains(parity.ComparisonClassification)
            ? parity.ComparisonClassification
            : "unmatched_incompatible_runs";

        var safeMismatches = (parity.ParityMismatches ?? [])
            .Where(AllowedParityMismatchCodes.Contains)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var safeSettings = (parity.SettingDifferences ?? [])
            .Where(s =>
                AllowedSettingNames.Contains(s.SettingName) &&
                AllowedSettingValues.Contains(s.LeftValue) &&
                AllowedSettingValues.Contains(s.RightValue) &&
                AllowedSettingClassifications.Contains(s.Classification))
            .ToArray();

        var safeSchemaDiffs = (parity.WorkflowSchemaDifferences ?? [])
            .Select(sd =>
            {
                var leftStripped = (sd.LeftStrippedConstraints ?? [])
                    .Where(BenchmarkFingerprintCalculator.IsSafeStrippedConstraint)
                    .ToArray();
                var rightStripped = (sd.RightStrippedConstraints ?? [])
                    .Where(BenchmarkFingerprintCalculator.IsSafeStrippedConstraint)
                    .ToArray();

                return sd with
                {
                    Workflow = BenchmarkTelemetrySerializer.SafeWorkflow(sd.Workflow),
                    SchemaName = sd.SchemaName is "knowledge_extraction_v1" or "knowledge_extraction_v3" or "retrieval_generation_v1" or "retrieval_generation_v3" or "answer_evaluation_v3" or "answer_evaluation_v5"
                        ? sd.SchemaName
                        : BenchmarkTelemetryVersions.UnknownValue,
                    SchemaVersion = sd.SchemaVersion is "1.0" or "1.2" or "1.3" or "1.4"
                        ? sd.SchemaVersion
                        : BenchmarkTelemetryVersions.UnknownValue,
                    CanonicalSchemaHash = BenchmarkTelemetrySerializer.SafeHash(sd.CanonicalSchemaHash),
                    LeftSchemaEnvelopeMode = AllowedSettingValues.Contains(sd.LeftSchemaEnvelopeMode)
                        ? sd.LeftSchemaEnvelopeMode
                        : BenchmarkTelemetryVersions.UnknownValue,
                    RightSchemaEnvelopeMode = AllowedSettingValues.Contains(sd.RightSchemaEnvelopeMode)
                        ? sd.RightSchemaEnvelopeMode
                        : BenchmarkTelemetryVersions.UnknownValue,
                    LeftProviderSchemaHash = BenchmarkTelemetrySerializer.SafeHash(sd.LeftProviderSchemaHash),
                    RightProviderSchemaHash = BenchmarkTelemetrySerializer.SafeHash(sd.RightProviderSchemaHash),
                    LeftStrippedConstraintCount = leftStripped.Length,
                    RightStrippedConstraintCount = rightStripped.Length,
                    LeftStrippedConstraints = leftStripped,
                    RightStrippedConstraints = rightStripped,
                    AuthoritativeLocalValidator = BenchmarkTelemetrySerializer.AllowedValidatorNames.Contains(sd.AuthoritativeLocalValidator)
                        ? sd.AuthoritativeLocalValidator
                        : BenchmarkTelemetryVersions.UnknownValue
                };
            }).ToArray();

        var safeMissingMeta = (parity.MissingOrUnknownMetadata ?? [])
            .Where(AllowedMissingMetadataCodes.Contains)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        return parity with
        {
            ComparisonClassification = safeClassification,
            ParityMismatches = safeMismatches,
            SettingDifferences = safeSettings,
            WorkflowSchemaDifferences = safeSchemaDiffs,
            MissingOrUnknownMetadata = safeMissingMeta
        };
    }

    private static BenchmarkWorkflowSideAggregate SanitizeSideAggregate(BenchmarkWorkflowSideAggregate side) =>
        side with
        {
            PassRateOverExecuted = SafeSignedMetric(side.PassRateOverExecuted),
            PassRateOverPlanned = SafeSignedMetric(side.PassRateOverPlanned),
            CaseLatency = BenchmarkTelemetrySerializer.SanitizeLatencyDistribution(side.CaseLatency),
            AttemptLatency = BenchmarkTelemetrySerializer.SanitizeLatencyDistribution(side.AttemptLatency),
            Usage = BenchmarkTelemetrySerializer.SanitizeAggregatedUsage(side.Usage, side.PlannedCases, side.ExecutedCases)
        };

    private static double? SafeSignedMetric(double? value) =>
        value.HasValue && double.IsFinite(value.Value) && value.Value is >= -1.0 and <= 1.0
            ? Math.Round(value.Value, 6, MidpointRounding.AwayFromZero)
            : null;

    private static double? SafeLatencyDiff(double? value) =>
        value.HasValue && double.IsFinite(value.Value) && value.Value is >= -3_600_000 and <= 3_600_000
            ? Math.Round(value.Value, 3, MidpointRounding.AwayFromZero)
            : null;

    private static BenchmarkProviderParticipantSummary SanitizeParticipant(
        BenchmarkProviderParticipantSummary participant)
    {
        var resolved = BenchmarkProviderSelection.TryResolve(
            participant.ProviderIdentifier,
            participant.RequestedModel,
            out var sel,
            out _)
                ? sel
                : BenchmarkProviderSelection.Default;

        var returnedModels = (participant.ReturnedModels ?? [])
            .Select(m => BenchmarkFingerprintCalculator.ClassifyModelSnapshot(m, resolved.ModelIdentifier).ReturnedModel)
            .Where(m => m != BenchmarkTelemetryVersions.UnknownValue)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (returnedModels.Length == 0)
        {
            returnedModels = [BenchmarkTelemetryVersions.UnknownValue];
        }

        var snapshots = (participant.ModelSnapshots ?? [])
            .Select(s => BenchmarkFingerprintCalculator.ClassifyModelSnapshot(s, resolved.ModelIdentifier))
            .Where(s => s.Status == BenchmarkSnapshotStatus.DatedSnapshot)
            .Select(s => s.ModelSnapshot)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var revisions = (participant.SourceRevisions ?? [])
            .Select(BenchmarkFingerprintCalculator.ResolveSourceRevision)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (revisions.Length == 0)
        {
            revisions = [BenchmarkTelemetryVersions.UnknownValue];
        }

        return participant with
        {
            ProviderIdentifier = resolved.ProviderIdentifier,
            RequestedModel = resolved.ModelIdentifier,
            SchemaEnvelopeMode = resolved.SchemaEnvelopeMode,
            ReturnedModels = returnedModels,
            ModelSnapshots = snapshots,
            SnapshotStatus = participant.SnapshotStatus is
                "single_dated_snapshot" or "multiple_dated_snapshots" or "undated_identifier_only" or "mixed_dated_and_unknown"
                    ? participant.SnapshotStatus
                    : BenchmarkTelemetryVersions.UnknownValue,
            SourceRevisions = revisions
        };
    }

    private static BenchmarkComparisonEstimatedCosts SanitizeEstimatedCosts(
        BenchmarkComparisonEstimatedCosts costs) =>
        costs with
        {
            EstimateVersion = BenchmarkTelemetryVersions.CostEstimateVersion,
            CostBasis = BenchmarkCostEstimator.CostBasisLabel,
            IsEstimated = true,
            IsBilledCost = false,
            Left = SanitizeProviderCost(costs.Left),
            Right = SanitizeProviderCost(costs.Right)
        };

    private static BenchmarkProviderCostSummary SanitizeProviderCost(
        BenchmarkProviderCostSummary summary)
    {
        var resolved = BenchmarkProviderSelection.TryResolve(
            summary.ProviderIdentifier,
            summary.ModelIdentifier,
            out var sel,
            out _)
                ? sel
                : BenchmarkProviderSelection.Default;

        return summary with
        {
            EstimateVersion = BenchmarkTelemetryVersions.CostEstimateVersion,
            Currency = "USD",
            UnitBasis = "usd_per_1000000_tokens",
            RoundingMode = "MidpointRounding.AwayFromZero",
            CostBasis = BenchmarkCostEstimator.CostBasisLabel,
            IsEstimated = true,
            IsBilledCost = false,
            ProviderIdentifier = resolved.ProviderIdentifier,
            ModelIdentifier = resolved.ModelIdentifier,
            RateMetadata = SanitizeRateMetadata(summary.RateMetadata, resolved),
            MissingComponents = (summary.MissingComponents ?? []).Where(AllowedCostMissingComponentCodes.Contains).ToArray(),
            UnreportedSubcomponents = (summary.UnreportedSubcomponents ?? []).Where(AllowedCostUnreportedCodes.Contains).ToArray(),
            Runs = (summary.Runs ?? []).Select(r => r with
            {
                EstimateVersion = BenchmarkTelemetryVersions.CostEstimateVersion,
                Currency = "USD",
                UnitBasis = "usd_per_1000000_tokens",
                RoundingMode = "MidpointRounding.AwayFromZero",
                CostBasis = BenchmarkCostEstimator.CostBasisLabel,
                IsEstimated = true,
                IsBilledCost = false,
                Arm = BenchmarkTelemetrySerializer.SafeArm(r.Arm),
                RateMetadata = SanitizeRateMetadata(r.RateMetadata, resolved)!,
                MissingComponents = (r.MissingComponents ?? []).Where(AllowedCostMissingComponentCodes.Contains).ToArray(),
                UnreportedSubcomponents = (r.UnreportedSubcomponents ?? []).Where(AllowedCostUnreportedCodes.Contains).ToArray(),
                Workflows = (r.Workflows ?? []).Select(wf => wf with
                {
                    Workflow = BenchmarkTelemetrySerializer.SafeWorkflow(wf.Workflow),
                    Arm = BenchmarkTelemetrySerializer.SafeArm(wf.Arm),
                    MissingComponents = (wf.MissingComponents ?? []).Where(AllowedCostMissingComponentCodes.Contains).ToArray(),
                    UnreportedSubcomponents = (wf.UnreportedSubcomponents ?? []).Where(AllowedCostUnreportedCodes.Contains).ToArray()
                }).ToArray(),
                Cases = (r.Cases ?? []).Select(c => c with
                {
                    CaseId = BenchmarkFingerprintCalculator.IsKnownSafeCaseId(c.CaseId)
                        ? c.CaseId
                        : BenchmarkTelemetryVersions.UnknownValue,
                    Workflow = BenchmarkTelemetrySerializer.SafeWorkflow(c.Workflow),
                    MissingComponents = (c.MissingComponents ?? []).Where(AllowedCostMissingComponentCodes.Contains).ToArray(),
                    UnreportedSubcomponents = (c.UnreportedSubcomponents ?? []).Where(AllowedCostUnreportedCodes.Contains).ToArray(),
                    Attempts = (c.Attempts ?? []).Select(a => a with
                    {
                        AppliedPricingTier = a.AppliedPricingTier is "standard" or "long_context"
                            ? a.AppliedPricingTier
                            : BenchmarkTelemetryVersions.UnknownValue,
                        MissingComponents = (a.MissingComponents ?? []).Where(AllowedCostMissingComponentCodes.Contains).ToArray(),
                        UnreportedSubcomponents = (a.UnreportedSubcomponents ?? []).Where(AllowedCostUnreportedCodes.Contains).ToArray()
                    }).ToArray()
                }).ToArray()
            }).ToArray()
        };
    }

    private static BenchmarkRateMetadata? SanitizeRateMetadata(
        BenchmarkRateMetadata? metadata,
        BenchmarkProviderSelection resolved)
    {
        if (metadata is null)
        {
            return null;
        }

        var safeDate = DateOnly.TryParseExact(
            metadata.EffectiveDate,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedDate)
                ? parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : BenchmarkTelemetryVersions.UnknownValue;

        return metadata with
        {
            ProviderIdentifier = resolved.ProviderIdentifier,
            ModelIdentifier = resolved.ModelIdentifier,
            EffectiveDate = safeDate,
            SourceReference = BenchmarkCostEstimator.IsSafeSourceReference(metadata.SourceReference)
                ? metadata.SourceReference
                : null
        };
    }
}
