namespace ProviderBenchmark;

public static class BenchmarkTelemetryVersions
{
    public const string TelemetryVersion = "2.1";
    public const string ComparisonVersion = "1.0";
    public const string CostEstimateVersion = "1.0";
    public const string UnknownValue = "unknown";
}

public enum BenchmarkSnapshotStatus
{
    DatedSnapshot,
    UndatedModelIdentifier,
    Unknown
}

public enum BenchmarkCaseExecutionStatus
{
    Passed,
    Failed,
    Missing
}

public enum BenchmarkAttemptOutcome
{
    Succeeded,
    TransientHttpFailure,
    ProviderRequestFailed,
    TransportFailure,
    Timeout,
    Refusal,
    Incomplete,
    ResponseLimitExceeded,
    ResponseDecodeFailure
}

public enum BenchmarkFailureClassification
{
    Validation,
    ResponseDecode,
    Provenance,
    Provider,
    Refusal,
    Timeout,
    Scorer,
    RubricOrAdjudication
}

public enum BenchmarkUsageCompleteness
{
    Complete,
    IncompleteMissingAttemptUsage,
    IncompleteMissingCases,
    UnknownNoUsageReported,
    NoProviderAttempts
}

public sealed record BenchmarkDetailedTokenUsage(
    int? InputTokens,
    int? UncachedInputTokens,
    int? CachedInputTokens,
    int? CacheCreationInputTokens,
    int? OutputTokens,
    int? ReasoningOutputTokens,
    int? TotalTokens)
{
    public bool HasCompleteCoreUsage => InputTokens.HasValue && OutputTokens.HasValue;

    public bool HasAnyReportedUsage =>
        InputTokens.HasValue ||
        UncachedInputTokens.HasValue ||
        CachedInputTokens.HasValue ||
        CacheCreationInputTokens.HasValue ||
        OutputTokens.HasValue ||
        ReasoningOutputTokens.HasValue ||
        TotalTokens.HasValue;
}

public sealed record BenchmarkAggregatedTokenUsage(
    BenchmarkUsageCompleteness CompletenessStatus,
    bool IsComplete,
    int PlannedCases,
    int ExecutedCases,
    int MissingCases,
    int TotalAttempts,
    int AttemptsWithCompleteCoreUsage,
    int AttemptsMissingCoreUsage,
    int? InputTokens,
    int InputTokensReportedAttempts,
    int? UncachedInputTokens,
    int UncachedInputTokensReportedAttempts,
    int? CachedInputTokens,
    int CachedInputTokensReportedAttempts,
    int? CacheCreationInputTokens,
    int CacheCreationInputTokensReportedAttempts,
    int? OutputTokens,
    int OutputTokensReportedAttempts,
    int? ReasoningOutputTokens,
    int ReasoningOutputTokensReportedAttempts,
    int? TotalTokens);

public sealed record BenchmarkLatencyDistribution(
    int SampleCount,
    int MissingCount,
    double? MinMs,
    double? P50Ms,
    double? P90Ms,
    double? P95Ms,
    double? MaxMs,
    double? MeanMs,
    double? TotalMs);

public sealed record BenchmarkApiSettingsDescriptor(
    string Endpoint,
    string ApiSurface,
    string ApiVersion,
    string Region,
    string RequestWrapper,
    string SamplingConfiguration,
    bool? Store,
    string StoreSettingStatus,
    double? Temperature,
    string TemperatureStatus,
    double? TopP,
    int? TopK,
    int? Seed,
    string ReasoningOrThinkingSetting,
    string OutputTokenParameter,
    string OutputTokenSemantics);

public sealed record BenchmarkExecutionBoundsDescriptor(
    int MaximumInputBytesPerAttempt,
    int MaximumRequestBytesPerAttempt,
    int MaximumResponseBytesPerAttempt,
    int MaximumOutputTokensPerAttempt,
    int MaximumRetriesPerCase,
    int MaximumAttemptsPerCase,
    int RetryDelayMilliseconds,
    int CallDeadlineSeconds,
    string CallDeadlineScope,
    int ExtractionMaxRequestsPerProcess,
    int RetrievalMaxRequestsPerProcess,
    int EvaluationMaxRequestsPerProcess);

public sealed record BenchmarkWorkflowEnvelopeDescriptor(
    string Workflow,
    string SchemaName,
    string SchemaVersion,
    string SchemaEnvelopeMode,
    string CanonicalSchemaHash,
    string ProviderSchemaHash,
    bool MatchesCanonicalSchema,
    int StrippedConstraintCount,
    IReadOnlyList<AnthropicStrippedConstraint> StrippedConstraints,
    string AuthoritativeLocalValidator,
    string ContextProjectionMode,
    bool UsesPerCallRandomAliases);

public sealed record BenchmarkProviderEnvelopeDescriptor(
    string ProviderIdentifier,
    string RequestedModel,
    string SchemaEnvelopeMode,
    BenchmarkApiSettingsDescriptor ApiSettings,
    BenchmarkExecutionBoundsDescriptor ExecutionBounds,
    IReadOnlyList<string> UnknownOrUnpinnedSettings,
    IReadOnlyList<BenchmarkWorkflowEnvelopeDescriptor> Workflows);

public sealed record BenchmarkAttemptTelemetry(
    int AttemptNumber,
    bool IsRetry,
    bool RetriedAfterAttempt,
    string RequestedProvider,
    string RequestedModel,
    string ReturnedModel,
    string ModelSnapshot,
    BenchmarkSnapshotStatus SnapshotStatus,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    double? LatencyMs,
    int? HttpStatusCode,
    BenchmarkAttemptOutcome Outcome,
    string? DiagnosticCode,
    BenchmarkDetailedTokenUsage? Usage,
    string? WirePromptHash = null,
    string? WireSchemaHash = null,
    string? NormalizedContextHash = null);

public sealed record BenchmarkCaseTelemetry(
    string CaseId,
    string Workflow,
    string Arm,
    int RepeatIndex,
    int? CaseOrderIndex,
    BenchmarkCaseExecutionStatus Status,
    string RequestedProvider,
    string RequestedModel,
    string ReturnedModel,
    string ModelSnapshot,
    BenchmarkSnapshotStatus SnapshotStatus,
    string DatasetHash,
    string RubricHash,
    string ScorerHash,
    string PromptVersion,
    string PromptHash,
    string SchemaVersion,
    string CanonicalSchemaHash,
    string ProviderSchemaHash,
    string ContextHash,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    double? TotalLatencyMs,
    int AttemptCount,
    int RetryCount,
    bool SucceededAfterRetry,
    bool FailedAfterRetries,
    IReadOnlyList<BenchmarkFailureClassification> FailureClassifications,
    IReadOnlyList<BenchmarkV2ResultCode> V2ResultCodes,
    IReadOnlyList<BenchmarkDiagnostic> Diagnostics,
    BenchmarkAggregatedTokenUsage Usage,
    IReadOnlyList<BenchmarkAttemptTelemetry> Attempts,
    IReadOnlyList<BenchmarkValidationSubcode>? ValidationSubcodes = null);

public sealed record BenchmarkWorkflowTelemetrySummary(
    string Workflow,
    string Arm,
    string RequestedProvider,
    string RequestedModel,
    IReadOnlyList<string> ReturnedModels,
    IReadOnlyList<string> ModelSnapshots,
    string SnapshotConsistencyStatus,
    string DatasetVersion,
    string RubricVersion,
    string DatasetHash,
    string RubricHash,
    string ScorerHash,
    string PromptVersion,
    string PromptHash,
    string SchemaName,
    string SchemaVersion,
    string CanonicalSchemaHash,
    string ProviderSchemaHash,
    string AggregateContextHash,
    BenchmarkWorkflowEnvelopeDescriptor Envelope,
    int PlannedCaseCount,
    int ExecutedCaseCount,
    int MissingCaseCount,
    int CompletedWithoutProviderFailureCount,
    int PassedCaseCount,
    int FailedCaseCount,
    double? PassRateOverExecuted,
    double? PassRateOverPlanned,
    int TotalAttempts,
    int TotalRetries,
    int CasesWithRetries,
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

public sealed record BenchmarkRunTelemetry(
    string TelemetryVersion,
    string BenchmarkVersion,
    string SourceRevision,
    string Arm,
    int RepeatIndex,
    int? CellOrderIndex,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    double? TotalDurationMs,
    BenchmarkProviderEnvelopeDescriptor ProviderEnvelope,
    int PlannedCaseCount,
    int ExecutedCaseCount,
    int MissingCaseCount,
    int TotalAttempts,
    int TotalRetries,
    BenchmarkAggregatedTokenUsage Usage,
    IReadOnlyList<BenchmarkWorkflowTelemetrySummary> Workflows,
    IReadOnlyList<BenchmarkCaseTelemetry> Cases);
