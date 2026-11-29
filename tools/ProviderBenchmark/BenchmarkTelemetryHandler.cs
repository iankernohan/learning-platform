using System.Net;
using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace ProviderBenchmark;

public sealed class BenchmarkTelemetryCollector
{
    private readonly AsyncLocal<CaseTelemetryScope?> _activeCase = new();
    private readonly List<RecordedCaseExecution> _recordedCases = [];
    private readonly Lock _gate = new();
    private long _runStartTimestamp;

    public BenchmarkTelemetryCollector(
        TimeProvider? timeProvider = null,
        BenchmarkProviderSelection? providerSelection = null,
        LunaExperimentArm experimentArm = LunaExperimentArm.None,
        string? sourceRevision = null,
        int repeatIndex = 1,
        int? cellOrderIndex = null)
    {
        if (repeatIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(repeatIndex));
        }

        TimeProvider = timeProvider ?? TimeProvider.System;
        ProviderSelection = providerSelection ?? BenchmarkProviderSelection.Default;
        ExperimentArm = experimentArm;
        SourceRevision = BenchmarkFingerprintCalculator.ResolveSourceRevision(sourceRevision);
        RepeatIndex = repeatIndex;
        CellOrderIndex = cellOrderIndex;
    }

    public TimeProvider TimeProvider { get; }

    public BenchmarkProviderSelection ProviderSelection { get; }

    public LunaExperimentArm ExperimentArm { get; }

    public string SourceRevision { get; }

    public int RepeatIndex { get; }

    public int? CellOrderIndex { get; }

    public DateTimeOffset? RunStartedAtUtc { get; private set; }

    public DateTimeOffset? RunCompletedAtUtc { get; private set; }

    public double? RunDurationMs { get; private set; }

    public BenchmarkTelemetryHandler CreateHandler(string workflow, HttpMessageHandler innerHandler)
    {
        if (workflow is not ("extraction" or "retrieval" or "evaluation"))
        {
            throw new ArgumentOutOfRangeException(nameof(workflow));
        }

        return new BenchmarkTelemetryHandler(this, workflow, innerHandler);
    }

    public HttpClient CreateHttpClient(
        string workflow,
        HttpMessageHandler innerHandler,
        bool disposeHandler = true)
    {
        HttpMessageHandler pipeline = CreateHandler(workflow, innerHandler);
        if (ExperimentArm != LunaExperimentArm.None)
        {
            pipeline = new LunaContextExperimentHandler(workflow, ExperimentArm, pipeline);
        }

        return new HttpClient(pipeline, disposeHandler: disposeHandler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    public void ResetRun()
    {
        lock (_gate)
        {
            _recordedCases.Clear();
            RunStartedAtUtc = null;
            RunCompletedAtUtc = null;
            RunDurationMs = null;
            _runStartTimestamp = 0;
        }
    }

    internal void BeginRun()
    {
        lock (_gate)
        {
            _recordedCases.Clear();
            RunStartedAtUtc = TimeProvider.GetUtcNow();
            _runStartTimestamp = TimeProvider.GetTimestamp();
            RunCompletedAtUtc = null;
            RunDurationMs = null;
        }
    }

    internal void CompleteRun()
    {
        lock (_gate)
        {
            var endTimestamp = TimeProvider.GetTimestamp();
            RunCompletedAtUtc = TimeProvider.GetUtcNow();
            RunDurationMs = RunStartedAtUtc.HasValue
                ? RoundMs(TimeProvider.GetElapsedTime(_runStartTimestamp, endTimestamp).TotalMilliseconds)
                : null;
        }
    }

    internal CaseTelemetryScope BeginCase(
        string workflow,
        string caseId,
        int caseOrderIndex,
        CancellationToken callerCancellationToken)
    {
        var scope = new CaseTelemetryScope(
            this,
            workflow,
            caseId,
            caseOrderIndex,
            TimeProvider.GetUtcNow(),
            TimeProvider.GetTimestamp(),
            callerCancellationToken);
        _activeCase.Value = scope;
        return scope;
    }

    internal CaseTelemetryScope? CurrentCase => _activeCase.Value;

    internal void CompleteCase(
        CaseTelemetryScope scope,
        bool passed,
        IReadOnlyList<BenchmarkFailureClassification> failureClassifications,
        IReadOnlyList<BenchmarkV2ResultCode> v2ResultCodes,
        IReadOnlyList<BenchmarkDiagnostic> diagnostics,
        string? terminalProviderCode,
        object? provider,
        IReadOnlyList<BenchmarkValidationSubcode>? validationSubcodes = null)
    {
        if (ReferenceEquals(_activeCase.Value, scope))
        {
            _activeCase.Value = null;
        }

        var endTimestamp = TimeProvider.GetTimestamp();
        var completedAtUtc = TimeProvider.GetUtcNow();
        var totalLatencyMs = RoundMs(TimeProvider.GetElapsedTime(scope.StartTimestamp, endTimestamp).TotalMilliseconds);
        var attempts = FinalizeAttempts(scope, terminalProviderCode, provider);
        var safeValidationSubcodes = passed || validationSubcodes is not { Count: > 0 }
            ? null
            : validationSubcodes.Where(Enum.IsDefined).Distinct().Order().ToArray();
        if (safeValidationSubcodes is { Length: 0 })
        {
            safeValidationSubcodes = null;
        }

        var record = new RecordedCaseExecution(
            scope.CaseId,
            scope.Workflow,
            scope.CaseOrderIndex,
            passed,
            scope.StartedAtUtc,
            completedAtUtc,
            totalLatencyMs,
            failureClassifications,
            v2ResultCodes,
            diagnostics,
            attempts,
            safeValidationSubcodes);

        lock (_gate)
        {
            _recordedCases.Add(record);
        }
    }

    internal IReadOnlyList<RecordedCaseExecution> GetRecordedCases()
    {
        lock (_gate)
        {
            return _recordedCases.ToArray();
        }
    }

    public BenchmarkRunTelemetry BuildPartialV2Telemetry(
        BenchmarkWorkflowSelection selection = BenchmarkWorkflowSelection.All) =>
        BenchmarkRunTelemetryFactory.CreateV2(
            outcomes: [],
            selection: selection,
            collector: this);

    private IReadOnlyList<BenchmarkAttemptTelemetry> FinalizeAttempts(
        CaseTelemetryScope scope,
        string? terminalProviderCode,
        object? provider)
    {
        var attempts = scope.GetAttemptsSnapshot();
        var diag = provider as IProviderCallDiagnostics;
        var reportedAttemptCount = diag is null
            ? attempts.Count
            : Math.Clamp(Math.Max(diag.LastAttemptCount, attempts.Count), 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase);

        if (attempts.Count == 0 && reportedAttemptCount > 0)
        {
            // Fallback when BenchmarkTelemetryHandler was not wired into the HttpClient pipeline.
            var synthesized = new List<BenchmarkAttemptTelemetry>(reportedAttemptCount);
            for (var index = 1; index <= reportedAttemptCount; index++)
            {
                var isFinal = index == reportedAttemptCount;
                var (returnedModel, snapshot, snapshotStatus) = isFinal
                    ? BenchmarkFingerprintCalculator.ClassifyModelSnapshot(
                        diag?.LastModelSnapshot,
                        ProviderSelection.ModelIdentifier)
                    : (BenchmarkTelemetryVersions.UnknownValue,
                       BenchmarkTelemetryVersions.UnknownValue,
                       BenchmarkSnapshotStatus.Unknown);

                var fallbackUsage = isFinal && diag?.LastUsage is { } lastUsage
                    ? FromProviderUsage(lastUsage)
                    : null;

                var (outcome, code) = isFinal
                    ? MapProviderCodeToAttemptOutcome(terminalProviderCode)
                    : (BenchmarkAttemptOutcome.TransientHttpFailure, "provider_unavailable");

                synthesized.Add(new BenchmarkAttemptTelemetry(
                    AttemptNumber: index,
                    IsRetry: index > 1,
                    RetriedAfterAttempt: !isFinal,
                    RequestedProvider: ProviderSelection.ProviderIdentifier,
                    RequestedModel: ProviderSelection.ModelIdentifier,
                    ReturnedModel: returnedModel,
                    ModelSnapshot: snapshot,
                    SnapshotStatus: snapshotStatus,
                    StartedAtUtc: null,
                    CompletedAtUtc: null,
                    LatencyMs: null,
                    HttpStatusCode: null,
                    Outcome: outcome,
                    DiagnosticCode: code,
                    Usage: fallbackUsage));
            }

            return synthesized;
        }

        if (attempts.Count < reportedAttemptCount)
        {
            var padded = attempts.ToList();
            if (padded.Count > 0)
            {
                padded[^1] = padded[^1] with { RetriedAfterAttempt = true };
            }

            for (var index = padded.Count + 1; index <= reportedAttemptCount; index++)
            {
                var isFinal = index == reportedAttemptCount;
                var (outcome, code) = isFinal
                    ? MapProviderCodeToAttemptOutcome(terminalProviderCode)
                    : (BenchmarkAttemptOutcome.TransportFailure, "provider_unavailable");
                padded.Add(new BenchmarkAttemptTelemetry(
                    AttemptNumber: index,
                    IsRetry: index > 1,
                    RetriedAfterAttempt: !isFinal,
                    RequestedProvider: ProviderSelection.ProviderIdentifier,
                    RequestedModel: ProviderSelection.ModelIdentifier,
                    ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
                    ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
                    SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
                    StartedAtUtc: null,
                    CompletedAtUtc: null,
                    LatencyMs: null,
                    HttpStatusCode: null,
                    Outcome: outcome,
                    DiagnosticCode: code,
                    Usage: null));
            }

            attempts = padded;
        }

        if (attempts.Count > 0 && terminalProviderCode == "response_schema_invalid" &&
            attempts[^1].Outcome == BenchmarkAttemptOutcome.Succeeded)
        {
            var updated = attempts.ToArray();
            updated[^1] = updated[^1] with
            {
                Outcome = BenchmarkAttemptOutcome.ResponseDecodeFailure,
                DiagnosticCode = "response_schema_decode_failure"
            };
            return updated;
        }

        return attempts;
    }

    private static BenchmarkDetailedTokenUsage? FromProviderUsage(ProviderUsage usage)
    {
        var input = usage.InputTokens is >= 0 and <= 10_000_000 ? usage.InputTokens : null;
        var output = usage.OutputTokens is >= 0 and <= 10_000_000 ? usage.OutputTokens : null;
        if (input is null && output is null)
        {
            return null;
        }

        return new BenchmarkDetailedTokenUsage(
            InputTokens: input,
            UncachedInputTokens: null,
            CachedInputTokens: null,
            CacheCreationInputTokens: null,
            OutputTokens: output,
            ReasoningOutputTokens: null,
            TotalTokens: input.HasValue && output.HasValue ? input.Value + output.Value : null);
    }

    private static (BenchmarkAttemptOutcome Outcome, string? DiagnosticCode) MapProviderCodeToAttemptOutcome(
        string? code) =>
        code switch
        {
            null => (BenchmarkAttemptOutcome.Succeeded, null),
            "provider_refusal" => (BenchmarkAttemptOutcome.Refusal, "provider_refusal"),
            "provider_timeout" => (BenchmarkAttemptOutcome.Timeout, "provider_timeout"),
            "provider_incomplete" => (BenchmarkAttemptOutcome.Incomplete, "provider_incomplete"),
            "response_limit_exceeded" => (BenchmarkAttemptOutcome.ResponseLimitExceeded, "response_limit_exceeded"),
            "response_schema_invalid" => (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure"),
            "provider_request_failed" => (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_request_failed"),
            "provider_unavailable" => (BenchmarkAttemptOutcome.TransportFailure, "provider_unavailable"),
            _ => (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_failure")
        };

    internal static double RoundMs(double milliseconds) =>
        double.IsFinite(milliseconds) && milliseconds >= 0
            ? Math.Round(milliseconds, 3, MidpointRounding.AwayFromZero)
            : 0d;

    internal sealed class CaseTelemetryScope(
        BenchmarkTelemetryCollector collector,
        string workflow,
        string caseId,
        int caseOrderIndex,
        DateTimeOffset startedAtUtc,
        long startTimestamp,
        CancellationToken callerCancellationToken) : IDisposable
    {
        private readonly List<BenchmarkAttemptTelemetry> _attempts = [];
        private readonly Lock _attemptLock = new();

        public string Workflow { get; } = workflow;
        public string CaseId { get; } = caseId;
        public int CaseOrderIndex { get; } = caseOrderIndex;
        public DateTimeOffset StartedAtUtc { get; } = startedAtUtc;
        public long StartTimestamp { get; } = startTimestamp;
        public CancellationToken CallerCancellationToken { get; } = callerCancellationToken;

        public int NextAttemptNumber()
        {
            lock (_attemptLock)
            {
                if (_attempts.Count > 0)
                {
                    _attempts[^1] = _attempts[^1] with { RetriedAfterAttempt = true };
                }

                return _attempts.Count + 1;
            }
        }

        public void RecordAttempt(BenchmarkAttemptTelemetry attempt)
        {
            lock (_attemptLock)
            {
                _attempts.Add(attempt);
            }
        }

        public IReadOnlyList<BenchmarkAttemptTelemetry> GetAttemptsSnapshot()
        {
            lock (_attemptLock)
            {
                return _attempts.ToArray();
            }
        }

        public void Dispose()
        {
            if (ReferenceEquals(collector._activeCase.Value, this))
            {
                collector._activeCase.Value = null;
            }
        }
    }

    internal sealed record RecordedCaseExecution(
        string CaseId,
        string Workflow,
        int CaseOrderIndex,
        bool Passed,
        DateTimeOffset StartedAtUtc,
        DateTimeOffset CompletedAtUtc,
        double TotalLatencyMs,
        IReadOnlyList<BenchmarkFailureClassification> FailureClassifications,
        IReadOnlyList<BenchmarkV2ResultCode> V2ResultCodes,
        IReadOnlyList<BenchmarkDiagnostic> Diagnostics,
        IReadOnlyList<BenchmarkAttemptTelemetry> Attempts,
        IReadOnlyList<BenchmarkValidationSubcode>? ValidationSubcodes = null);
}

public sealed class BenchmarkTelemetryHandler(
    BenchmarkTelemetryCollector collector,
    string workflow,
    HttpMessageHandler innerHandler)
    : DelegatingHandler(innerHandler)
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var scope = collector.CurrentCase;
        var attemptNumber = scope?.NextAttemptNumber() ?? 1;
        var startedAtUtc = collector.TimeProvider.GetUtcNow();
        var startTimestamp = collector.TimeProvider.GetTimestamp();
        var provider = collector.ProviderSelection.ProviderIdentifier;
        var expectedModel = collector.ProviderSelection.ModelIdentifier;

        var (wirePromptHash, wireSchemaHash, normalizedContextHash) =
            await InspectWireRequestHashesAsync(request, workflow, cancellationToken);

        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (scope?.CallerCancellationToken.IsCancellationRequested == true)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            RecordExceptionAttempt(
                scope,
                attemptNumber,
                startedAtUtc,
                startTimestamp,
                provider,
                expectedModel,
                BenchmarkAttemptOutcome.Timeout,
                "provider_timeout",
                wirePromptHash,
                wireSchemaHash,
                normalizedContextHash);
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            RecordExceptionAttempt(
                scope,
                attemptNumber,
                startedAtUtc,
                startTimestamp,
                provider,
                expectedModel,
                BenchmarkAttemptOutcome.TransportFailure,
                "provider_unavailable",
                wirePromptHash,
                wireSchemaHash,
                normalizedContextHash);
            throw;
        }

        var statusCode = (int)response.StatusCode;
        if (response.Content is null)
        {
            var endTs = collector.TimeProvider.GetTimestamp();
            var completedAt = collector.TimeProvider.GetUtcNow();
            var (outcome, code) = ClassifyNonBodyStatus(response.StatusCode);
            scope?.RecordAttempt(new BenchmarkAttemptTelemetry(
                AttemptNumber: attemptNumber,
                IsRetry: attemptNumber > 1,
                RetriedAfterAttempt: false,
                RequestedProvider: provider,
                RequestedModel: expectedModel,
                ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
                ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
                SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
                StartedAtUtc: startedAtUtc,
                CompletedAtUtc: completedAt,
                LatencyMs: BenchmarkTelemetryCollector.RoundMs(
                    collector.TimeProvider.GetElapsedTime(startTimestamp, endTs).TotalMilliseconds),
                HttpStatusCode: statusCode,
                Outcome: outcome,
                DiagnosticCode: code,
                Usage: null,
                WirePromptHash: wirePromptHash,
                WireSchemaHash: wireSchemaHash,
                NormalizedContextHash: normalizedContextHash));
            return response;
        }

        if (response.Content.Headers.ContentLength is > BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt)
        {
            var endTs = collector.TimeProvider.GetTimestamp();
            var completedAt = collector.TimeProvider.GetUtcNow();
            scope?.RecordAttempt(new BenchmarkAttemptTelemetry(
                AttemptNumber: attemptNumber,
                IsRetry: attemptNumber > 1,
                RetriedAfterAttempt: false,
                RequestedProvider: provider,
                RequestedModel: expectedModel,
                ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
                ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
                SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
                StartedAtUtc: startedAtUtc,
                CompletedAtUtc: completedAt,
                LatencyMs: BenchmarkTelemetryCollector.RoundMs(
                    collector.TimeProvider.GetElapsedTime(startTimestamp, endTs).TotalMilliseconds),
                HttpStatusCode: statusCode,
                Outcome: BenchmarkAttemptOutcome.ResponseLimitExceeded,
                DiagnosticCode: "response_limit_exceeded",
                Usage: null,
                WirePromptHash: wirePromptHash,
                WireSchemaHash: wireSchemaHash,
                NormalizedContextHash: normalizedContextHash));
            return response;
        }

        byte[] bufferedBytes;
        bool exceededLimit;
        try
        {
            (bufferedBytes, exceededLimit) = await ReadBoundedBytesAsync(
                response.Content,
                BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt,
                cancellationToken);
        }
        catch (OperationCanceledException) when (scope?.CallerCancellationToken.IsCancellationRequested == true)
        {
            response.Dispose();
            throw;
        }
        catch (OperationCanceledException)
        {
            response.Dispose();
            RecordExceptionAttempt(
                scope,
                attemptNumber,
                startedAtUtc,
                startTimestamp,
                provider,
                expectedModel,
                BenchmarkAttemptOutcome.Timeout,
                "provider_timeout",
                wirePromptHash,
                wireSchemaHash,
                normalizedContextHash);
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            response.Dispose();
            RecordExceptionAttempt(
                scope,
                attemptNumber,
                startedAtUtc,
                startTimestamp,
                provider,
                expectedModel,
                BenchmarkAttemptOutcome.TransportFailure,
                "provider_unavailable",
                wirePromptHash,
                wireSchemaHash,
                normalizedContextHash);
            throw;
        }

        ReplaceResponseContent(response, bufferedBytes);
        var finishTimestamp = collector.TimeProvider.GetTimestamp();
        var completedAtUtc = collector.TimeProvider.GetUtcNow();
        var latencyMs = BenchmarkTelemetryCollector.RoundMs(
            collector.TimeProvider.GetElapsedTime(startTimestamp, finishTimestamp).TotalMilliseconds);

        if (exceededLimit)
        {
            scope?.RecordAttempt(new BenchmarkAttemptTelemetry(
                AttemptNumber: attemptNumber,
                IsRetry: attemptNumber > 1,
                RetriedAfterAttempt: false,
                RequestedProvider: provider,
                RequestedModel: expectedModel,
                ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
                ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
                SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
                StartedAtUtc: startedAtUtc,
                CompletedAtUtc: completedAtUtc,
                LatencyMs: latencyMs,
                HttpStatusCode: statusCode,
                Outcome: BenchmarkAttemptOutcome.ResponseLimitExceeded,
                DiagnosticCode: "response_limit_exceeded",
                Usage: null,
                WirePromptHash: wirePromptHash,
                WireSchemaHash: wireSchemaHash,
                NormalizedContextHash: normalizedContextHash));
            return response;
        }

        var parsed = BenchmarkResponseTelemetryParser.Parse(
            provider,
            expectedModel,
            response.StatusCode,
            bufferedBytes);

        scope?.RecordAttempt(new BenchmarkAttemptTelemetry(
            AttemptNumber: attemptNumber,
            IsRetry: attemptNumber > 1,
            RetriedAfterAttempt: false,
            RequestedProvider: provider,
            RequestedModel: expectedModel,
            ReturnedModel: parsed.ReturnedModel,
            ModelSnapshot: parsed.ModelSnapshot,
            SnapshotStatus: parsed.SnapshotStatus,
            StartedAtUtc: startedAtUtc,
            CompletedAtUtc: completedAtUtc,
            LatencyMs: latencyMs,
            HttpStatusCode: statusCode,
            Outcome: parsed.Outcome,
            DiagnosticCode: parsed.DiagnosticCode,
            Usage: parsed.Usage,
            WirePromptHash: wirePromptHash,
            WireSchemaHash: wireSchemaHash,
            NormalizedContextHash: normalizedContextHash));

        return response;
    }

    private void RecordExceptionAttempt(
        BenchmarkTelemetryCollector.CaseTelemetryScope? scope,
        int attemptNumber,
        DateTimeOffset startedAtUtc,
        long startTimestamp,
        string provider,
        string expectedModel,
        BenchmarkAttemptOutcome outcome,
        string diagnosticCode,
        string? wirePromptHash,
        string? wireSchemaHash,
        string? normalizedContextHash)
    {
        if (scope is null)
        {
            return;
        }

        var endTimestamp = collector.TimeProvider.GetTimestamp();
        var completedAtUtc = collector.TimeProvider.GetUtcNow();
        var latencyMs = BenchmarkTelemetryCollector.RoundMs(
            collector.TimeProvider.GetElapsedTime(startTimestamp, endTimestamp).TotalMilliseconds);

        scope.RecordAttempt(new BenchmarkAttemptTelemetry(
            AttemptNumber: attemptNumber,
            IsRetry: attemptNumber > 1,
            RetriedAfterAttempt: false,
            RequestedProvider: provider,
            RequestedModel: expectedModel,
            ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
            ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
            SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
            StartedAtUtc: startedAtUtc,
            CompletedAtUtc: completedAtUtc,
            LatencyMs: latencyMs,
            HttpStatusCode: null,
            Outcome: outcome,
            DiagnosticCode: diagnosticCode,
            Usage: null,
            WirePromptHash: wirePromptHash,
            WireSchemaHash: wireSchemaHash,
            NormalizedContextHash: normalizedContextHash));
    }

    private static async Task<(string? PromptHash, string? SchemaHash, string? ContextHash)> InspectWireRequestHashesAsync(
        HttpRequestMessage request,
        string workflow,
        CancellationToken cancellationToken)
    {
        if (request.Content is null)
        {
            return (null, null, null);
        }

        try
        {
            var requestBytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            if (requestBytes.Length == 0 || requestBytes.Length > BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt)
            {
                return (null, null, null);
            }

            using var document = JsonDocument.Parse(requestBytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, null, null);
            }

            string? promptHash = null;
            string? schemaHash = null;
            string? contextHash = null;

            if (root.TryGetProperty("input", out var input) &&
                input.ValueKind == JsonValueKind.Array &&
                input.GetArrayLength() >= 2)
            {
                if (input[0].TryGetProperty("content", out var sysContent) &&
                    sysContent.ValueKind == JsonValueKind.String &&
                    sysContent.GetString() is { } sysText)
                {
                    promptHash = BenchmarkFingerprintCalculator.ComputePromptHash(sysText);
                }

                if (input[1].TryGetProperty("content", out var usrContent) &&
                    usrContent.ValueKind == JsonValueKind.String &&
                    usrContent.GetString() is { } usrText)
                {
                    contextHash = BenchmarkFingerprintCalculator.ComputeNormalizedContextHash(workflow, usrText);
                }

                if (root.TryGetProperty("text", out var textNode) &&
                    textNode.ValueKind == JsonValueKind.Object &&
                    textNode.TryGetProperty("format", out var formatNode) &&
                    formatNode.ValueKind == JsonValueKind.Object &&
                    formatNode.TryGetProperty("schema", out var schemaNode) &&
                    schemaNode.ValueKind == JsonValueKind.Object)
                {
                    schemaHash = BenchmarkFingerprintCalculator.ComputeSchemaHash(schemaNode);
                }
            }
            else
            {
                if (root.TryGetProperty("system", out var systemProp) &&
                    systemProp.ValueKind == JsonValueKind.String &&
                    systemProp.GetString() is { } sysText)
                {
                    promptHash = BenchmarkFingerprintCalculator.ComputePromptHash(sysText);
                }

                if (root.TryGetProperty("messages", out var messages) &&
                    messages.ValueKind == JsonValueKind.Array &&
                    messages.GetArrayLength() >= 1 &&
                    messages[0].TryGetProperty("content", out var usrContent) &&
                    usrContent.ValueKind == JsonValueKind.String &&
                    usrContent.GetString() is { } usrText)
                {
                    contextHash = BenchmarkFingerprintCalculator.ComputeNormalizedContextHash(workflow, usrText);
                }

                if (root.TryGetProperty("output_config", out var outputConfig) &&
                    outputConfig.ValueKind == JsonValueKind.Object &&
                    outputConfig.TryGetProperty("format", out var formatNode) &&
                    formatNode.ValueKind == JsonValueKind.Object &&
                    formatNode.TryGetProperty("schema", out var schemaNode) &&
                    schemaNode.ValueKind == JsonValueKind.Object)
                {
                    schemaHash = BenchmarkFingerprintCalculator.ComputeSchemaHash(schemaNode);
                }
            }

            return (promptHash, schemaHash, contextHash);
        }
        catch
        {
            return (null, null, null);
        }
    }

    private static async Task<(byte[] Bytes, bool ExceededLimit)> ReadBoundedBytesAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8_192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                return (buffer.ToArray(), false);
            }

            if (buffer.Length + read > maximumBytes)
            {
                var remainingToExceed = (maximumBytes + 1) - (int)buffer.Length;
                buffer.Write(chunk, 0, Math.Min(read, Math.Max(1, remainingToExceed)));
                return (buffer.ToArray(), true);
            }

            buffer.Write(chunk, 0, read);
        }
    }

    private static void ReplaceResponseContent(HttpResponseMessage response, byte[] bytes)
    {
        var original = response.Content!;
        var replacement = new ByteArrayContent(bytes);
        foreach (var header in original.Headers)
        {
            if (string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            replacement.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        replacement.Headers.ContentLength = bytes.Length;
        original.Dispose();
        response.Content = replacement;
    }

    private static (BenchmarkAttemptOutcome Outcome, string? DiagnosticCode) ClassifyNonBodyStatus(
        HttpStatusCode statusCode)
    {
        if ((int)statusCode is >= 200 and < 300)
        {
            return (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
        }

        return IsTransient(statusCode)
            ? (BenchmarkAttemptOutcome.TransientHttpFailure, "provider_unavailable")
            : (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_request_failed");
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;
}

internal static class BenchmarkResponseTelemetryParser
{
    public sealed record ParsedAttemptMetadata(
        string ReturnedModel,
        string ModelSnapshot,
        BenchmarkSnapshotStatus SnapshotStatus,
        BenchmarkDetailedTokenUsage? Usage,
        BenchmarkAttemptOutcome Outcome,
        string? DiagnosticCode);

    public static ParsedAttemptMetadata Parse(
        string providerIdentifier,
        string expectedModelIdentifier,
        HttpStatusCode statusCode,
        byte[] responseBytes)
    {
        var isSuccess = (int)statusCode is >= 200 and < 300;
        var isTransient = statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
            (int)statusCode >= 500;

        string returnedModel = BenchmarkTelemetryVersions.UnknownValue;
        string modelSnapshot = BenchmarkTelemetryVersions.UnknownValue;
        var snapshotStatus = BenchmarkSnapshotStatus.Unknown;
        BenchmarkDetailedTokenUsage? usage = null;

        if (responseBytes.Length == 0)
        {
            var emptyOutcome = !isSuccess
                ? (isTransient
                    ? (BenchmarkAttemptOutcome.TransientHttpFailure, "provider_unavailable")
                    : (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_request_failed"))
                : (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
            return new ParsedAttemptMetadata(
                returnedModel,
                modelSnapshot,
                snapshotStatus,
                null,
                emptyOutcome.Item1,
                emptyOutcome.Item2);
        }

        try
        {
            using var document = JsonDocument.Parse(responseBytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                var nonObjectOutcome = !isSuccess
                    ? (isTransient
                        ? (BenchmarkAttemptOutcome.TransientHttpFailure, "provider_unavailable")
                        : (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_request_failed"))
                    : (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
                return new ParsedAttemptMetadata(
                    returnedModel,
                    modelSnapshot,
                    snapshotStatus,
                    null,
                    nonObjectOutcome.Item1,
                    nonObjectOutcome.Item2);
            }

            if (root.TryGetProperty("model", out var modelProp) &&
                modelProp.ValueKind == JsonValueKind.String)
            {
                (returnedModel, modelSnapshot, snapshotStatus) =
                    BenchmarkFingerprintCalculator.ClassifyModelSnapshot(
                        modelProp.GetString(),
                        expectedModelIdentifier);
            }

            if (root.TryGetProperty("usage", out var usageProp) &&
                usageProp.ValueKind == JsonValueKind.Object)
            {
                usage = providerIdentifier == BenchmarkProviders.Anthropic
                    ? ReadAnthropicUsage(usageProp)
                    : ReadOpenAiUsage(usageProp);
            }

            if (!isSuccess)
            {
                var httpFailure = isTransient
                    ? (BenchmarkAttemptOutcome.TransientHttpFailure, "provider_unavailable")
                    : (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_request_failed");
                return new ParsedAttemptMetadata(
                    returnedModel,
                    modelSnapshot,
                    snapshotStatus,
                    usage,
                    httpFailure.Item1,
                    httpFailure.Item2);
            }

            var (envelopeOutcome, diagnosticCode) = providerIdentifier == BenchmarkProviders.Anthropic
                ? InspectAnthropicSuccessEnvelope(root)
                : InspectOpenAiSuccessEnvelope(root);

            return new ParsedAttemptMetadata(
                returnedModel,
                modelSnapshot,
                snapshotStatus,
                usage,
                envelopeOutcome,
                diagnosticCode);
        }
        catch (JsonException)
        {
            var malformedOutcome = !isSuccess
                ? (isTransient
                    ? (BenchmarkAttemptOutcome.TransientHttpFailure, "provider_unavailable")
                    : (BenchmarkAttemptOutcome.ProviderRequestFailed, "provider_request_failed"))
                : (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
            return new ParsedAttemptMetadata(
                returnedModel,
                modelSnapshot,
                snapshotStatus,
                usage,
                malformedOutcome.Item1,
                malformedOutcome.Item2);
        }
    }

    private static BenchmarkDetailedTokenUsage? ReadOpenAiUsage(JsonElement usage)
    {
        var inputTokens = ReadOptionalTokenCount(usage, "input_tokens", out var inputInvalid);
        var outputTokens = ReadOptionalTokenCount(usage, "output_tokens", out var outputInvalid);
        if (inputInvalid)
        {
            inputTokens = null;
        }

        if (outputInvalid)
        {
            outputTokens = null;
        }

        int? cachedTokens = null;
        int? uncachedInputTokens = null;
        if (usage.TryGetProperty("input_tokens_details", out var inputDetails) &&
            inputDetails.ValueKind == JsonValueKind.Object)
        {
            var parsedCached = ReadOptionalTokenCount(inputDetails, "cached_tokens", out var cachedInvalid);
            if (!cachedInvalid && parsedCached.HasValue &&
                (!inputTokens.HasValue || parsedCached.Value <= inputTokens.Value))
            {
                cachedTokens = parsedCached.Value;
                if (inputTokens.HasValue)
                {
                    uncachedInputTokens = inputTokens.Value - parsedCached.Value;
                }
            }
        }

        int? reasoningTokens = null;
        if (usage.TryGetProperty("output_tokens_details", out var outputDetails) &&
            outputDetails.ValueKind == JsonValueKind.Object)
        {
            var parsedReasoning = ReadOptionalTokenCount(outputDetails, "reasoning_tokens", out var reasoningInvalid);
            if (!reasoningInvalid && parsedReasoning.HasValue &&
                (!outputTokens.HasValue || parsedReasoning.Value <= outputTokens.Value))
            {
                reasoningTokens = parsedReasoning.Value;
            }
        }

        var totalTokens = inputTokens.HasValue && outputTokens.HasValue &&
            (long)inputTokens.Value + outputTokens.Value <= 20_000_000
                ? inputTokens.Value + outputTokens.Value
                : (int?)null;

        var result = new BenchmarkDetailedTokenUsage(
            InputTokens: inputTokens,
            UncachedInputTokens: uncachedInputTokens,
            CachedInputTokens: cachedTokens,
            CacheCreationInputTokens: null,
            OutputTokens: outputTokens,
            ReasoningOutputTokens: reasoningTokens,
            TotalTokens: totalTokens);

        return result.HasAnyReportedUsage ? result : null;
    }

    private static BenchmarkDetailedTokenUsage? ReadAnthropicUsage(JsonElement usage)
    {
        var uncachedInput = ReadOptionalTokenCount(usage, "input_tokens", out var baseInvalid);
        var cacheCreation = ReadOptionalTokenCount(usage, "cache_creation_input_tokens", out var createInvalid);
        var cacheRead = ReadOptionalTokenCount(usage, "cache_read_input_tokens", out var readInvalid);
        var outputTokens = ReadOptionalTokenCount(usage, "output_tokens", out var outputInvalid);
        var reasoningTokens = ReadOptionalTokenCount(usage, "thinking_tokens", out var thinkingInvalid);

        if (baseInvalid)
        {
            uncachedInput = null;
        }

        if (createInvalid)
        {
            cacheCreation = null;
        }

        if (readInvalid)
        {
            cacheRead = null;
        }

        if (outputInvalid)
        {
            outputTokens = null;
        }

        if (thinkingInvalid || (reasoningTokens.HasValue && outputTokens.HasValue && reasoningTokens.Value > outputTokens.Value))
        {
            reasoningTokens = null;
        }

        int? totalInput = null;
        if (uncachedInput.HasValue && !createInvalid && !readInvalid)
        {
            var sum = (long)uncachedInput.Value + (cacheCreation ?? 0) + (cacheRead ?? 0);
            if (sum is >= 0 and <= 10_000_000)
            {
                totalInput = (int)sum;
            }
        }

        var totalTokens = totalInput.HasValue && outputTokens.HasValue &&
            (long)totalInput.Value + outputTokens.Value <= 20_000_000
                ? totalInput.Value + outputTokens.Value
                : (int?)null;

        var result = new BenchmarkDetailedTokenUsage(
            InputTokens: totalInput,
            UncachedInputTokens: uncachedInput,
            CachedInputTokens: cacheRead,
            CacheCreationInputTokens: cacheCreation,
            OutputTokens: outputTokens,
            ReasoningOutputTokens: reasoningTokens,
            TotalTokens: totalTokens);

        return result.HasAnyReportedUsage ? result : null;
    }

    private static int? ReadOptionalTokenCount(JsonElement container, string propertyName, out bool isInvalid)
    {
        isInvalid = false;
        if (!container.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out var count) &&
            count is >= 0 and <= 10_000_000)
        {
            return count;
        }

        isInvalid = true;
        return null;
    }

    private static (BenchmarkAttemptOutcome Outcome, string? DiagnosticCode) InspectOpenAiSuccessEnvelope(
        JsonElement root)
    {
        if (!root.TryGetProperty("status", out var status) ||
            status.ValueKind != JsonValueKind.String ||
            status.GetString() != "completed" ||
            !root.TryGetProperty("output", out var output) ||
            output.ValueKind != JsonValueKind.Array)
        {
            return (BenchmarkAttemptOutcome.Incomplete, "provider_incomplete");
        }

        string? outputText = null;
        foreach (var item in output.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var part in content.EnumerateArray())
            {
                if (part.ValueKind != JsonValueKind.Object ||
                    !part.TryGetProperty("type", out var typeProp) ||
                    typeProp.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var partType = typeProp.GetString();
                if (partType == "refusal")
                {
                    return (BenchmarkAttemptOutcome.Refusal, "provider_refusal");
                }

                if (partType == "output_text" &&
                    part.TryGetProperty("text", out var textProp) &&
                    textProp.ValueKind == JsonValueKind.String)
                {
                    if (outputText is not null)
                    {
                        return (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
                    }

                    outputText = textProp.GetString();
                }
            }
        }

        return string.IsNullOrWhiteSpace(outputText)
            ? (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure")
            : (BenchmarkAttemptOutcome.Succeeded, null);
    }

    private static (BenchmarkAttemptOutcome Outcome, string? DiagnosticCode) InspectAnthropicSuccessEnvelope(
        JsonElement root)
    {
        if (root.TryGetProperty("type", out var typeProp) &&
            (typeProp.ValueKind != JsonValueKind.String || typeProp.GetString() != "message"))
        {
            return (BenchmarkAttemptOutcome.Incomplete, "provider_incomplete");
        }

        if (!root.TryGetProperty("stop_reason", out var stopReason) ||
            stopReason.ValueKind != JsonValueKind.String)
        {
            return (BenchmarkAttemptOutcome.Incomplete, "provider_incomplete");
        }

        var stopReasonValue = stopReason.GetString();
        if (stopReasonValue == "refusal")
        {
            return (BenchmarkAttemptOutcome.Refusal, "provider_refusal");
        }

        if (stopReasonValue != "end_turn")
        {
            return (BenchmarkAttemptOutcome.Incomplete, "provider_incomplete");
        }

        if (!root.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.Array)
        {
            return (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
        }

        string? jsonText = null;
        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object ||
                !block.TryGetProperty("type", out var blockType) ||
                blockType.ValueKind != JsonValueKind.String)
            {
                return (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
            }

            var blockTypeValue = blockType.GetString();
            if (blockTypeValue is "thinking" or "redacted_thinking")
            {
                continue;
            }

            if (blockTypeValue == "text" &&
                block.TryGetProperty("text", out var textProp) &&
                textProp.ValueKind == JsonValueKind.String)
            {
                if (jsonText is not null)
                {
                    return (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
                }

                jsonText = textProp.GetString();
                continue;
            }

            return (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure");
        }

        return string.IsNullOrWhiteSpace(jsonText)
            ? (BenchmarkAttemptOutcome.ResponseDecodeFailure, "response_schema_decode_failure")
            : (BenchmarkAttemptOutcome.Succeeded, null);
    }
}

public static class BenchmarkRunTelemetryFactory
{
    public static BenchmarkRunTelemetry CreateV2(
        IReadOnlyList<BenchmarkV2CaseOutcome> outcomes,
        BenchmarkWorkflowSelection selection = BenchmarkWorkflowSelection.All,
        BenchmarkTelemetryCollector? collector = null,
        BenchmarkProviderSelection? providerSelection = null,
        LunaExperimentArm lunaExperiment = LunaExperimentArm.None,
        string? sourceRevision = null,
        int repeatIndex = 1,
        int? cellOrderIndex = null)
    {
        var provider = collector?.ProviderSelection ?? providerSelection ?? BenchmarkProviderSelection.Default;
        var arm = collector?.ExperimentArm ?? lunaExperiment;
        var armName = BenchmarkFingerprintCalculator.FormatArm(arm);
        var resolvedRevision = collector?.SourceRevision ??
            BenchmarkFingerprintCalculator.ResolveSourceRevision(sourceRevision);
        var effectiveRepeat = collector?.RepeatIndex ?? repeatIndex;
        var effectiveCellOrder = collector?.CellOrderIndex ?? cellOrderIndex;
        var envelope = BenchmarkFingerprintCalculator.CreateProviderEnvelope(provider, arm);

        var selectedWorkflows = GetSelectedWorkflows(selection);
        var fullV2Manifest = CreateFullPlannedV2Manifest(selectedWorkflows, arm);
        var workflowManifestByWorkflow = fullV2Manifest.Workflows.ToDictionary(w => w.Workflow, StringComparer.Ordinal);
        var recordedByKey = (collector?.GetRecordedCases() ?? [])
            .GroupBy(r => (r.Workflow, r.CaseId))
            .ToDictionary(g => g.Key, g => g.Last());
        var outcomeByKey = outcomes
            .GroupBy(o => (o.Workflow, o.CaseId))
            .ToDictionary(g => g.Key, g => g.Last());

        var caseTelemetryList = new List<BenchmarkCaseTelemetry>();
        var workflowSummaries = new List<BenchmarkWorkflowTelemetrySummary>();

        foreach (var workflow in selectedWorkflows)
        {
            var plannedCaseIds = BenchmarkFingerprintCalculator.GetPlannedCaseIds("2", workflow);
            var wfManifest = workflowManifestByWorkflow[workflow];
            var wfEnvelope = envelope.Workflows.Single(w => w.Workflow == workflow);
            var expectedPromptHash = BenchmarkFingerprintCalculator.ComputePromptHash(
                BenchmarkFingerprintCalculator.ComputePromptText(workflow, arm));

            var wfCases = new List<BenchmarkCaseTelemetry>(plannedCaseIds.Count);
            foreach (var caseId in plannedCaseIds)
            {
                recordedByKey.TryGetValue((workflow, caseId), out var recorded);
                outcomeByKey.TryGetValue((workflow, caseId), out var v2Outcome);

                var expectedContextHash = BenchmarkFingerprintCalculator.ComputeFixtureCaseContextHash(
                    "2", workflow, caseId, arm);

                if (recorded is null && v2Outcome is null)
                {
                    var missingUsage = AggregateAttempts([], plannedCases: 1, executedCases: 0);
                    wfCases.Add(new BenchmarkCaseTelemetry(
                        CaseId: caseId,
                        Workflow: workflow,
                        Arm: armName,
                        RepeatIndex: effectiveRepeat,
                        CaseOrderIndex: null,
                        Status: BenchmarkCaseExecutionStatus.Missing,
                        RequestedProvider: provider.ProviderIdentifier,
                        RequestedModel: provider.ModelIdentifier,
                        ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
                        ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
                        SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
                        DatasetHash: wfManifest.DatasetHash,
                        RubricHash: wfManifest.RubricHash,
                        ScorerHash: wfManifest.ScorerHash,
                        PromptVersion: wfManifest.PromptVersion,
                        PromptHash: expectedPromptHash,
                        SchemaVersion: wfManifest.SchemaVersion,
                        CanonicalSchemaHash: wfEnvelope.CanonicalSchemaHash,
                        ProviderSchemaHash: wfEnvelope.ProviderSchemaHash,
                        ContextHash: expectedContextHash,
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
                        Usage: missingUsage,
                        Attempts: []));
                    continue;
                }

                var passed = v2Outcome?.Passed ?? recorded!.Passed;
                var v2Codes = v2Outcome?.ResultCodes ?? recorded?.V2ResultCodes ?? [];
                var attempts = recorded?.Attempts ??
                    BuildFallbackAttemptsFromV2Outcome(v2Outcome!, provider);
                var attemptCount = recorded is not null
                    ? attempts.Count
                    : Math.Clamp(v2Outcome!.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase);
                var retryCount = Math.Max(0, attemptCount - 1);

                var classifications = recorded?.FailureClassifications is { Count: > 0 } existingClassifications &&
                    v2Outcome is null
                        ? existingClassifications
                        : ClassifyV2CaseFailures(passed, v2Codes, recorded?.FailureClassifications);

                var diagnostics = recorded?.Diagnostics is { Count: > 0 } existingDiagnostics && v2Outcome is null
                    ? existingDiagnostics
                    : BuildV2Diagnostics(passed, v2Codes, recorded?.Diagnostics);

                var (returnedModel, modelSnapshot, snapshotStatus) = ResolveCaseModelSnapshot(
                    attempts,
                    v2Outcome?.ModelSnapshot,
                    provider.ModelIdentifier);

                var finalWirePromptHash = attempts.LastOrDefault(a => a.WirePromptHash is not null)?.WirePromptHash
                    ?? expectedPromptHash;
                var finalWireSchemaHash = attempts.LastOrDefault(a => a.WireSchemaHash is not null)?.WireSchemaHash
                    ?? wfEnvelope.ProviderSchemaHash;
                var finalContextHash = attempts.LastOrDefault(a => a.NormalizedContextHash is not null)?.NormalizedContextHash
                    ?? expectedContextHash;

                var caseUsage = AggregateAttempts(attempts, plannedCases: 1, executedCases: 1);

                wfCases.Add(new BenchmarkCaseTelemetry(
                    CaseId: caseId,
                    Workflow: workflow,
                    Arm: armName,
                    RepeatIndex: effectiveRepeat,
                    CaseOrderIndex: recorded?.CaseOrderIndex,
                    Status: passed ? BenchmarkCaseExecutionStatus.Passed : BenchmarkCaseExecutionStatus.Failed,
                    RequestedProvider: provider.ProviderIdentifier,
                    RequestedModel: provider.ModelIdentifier,
                    ReturnedModel: returnedModel,
                    ModelSnapshot: modelSnapshot,
                    SnapshotStatus: snapshotStatus,
                    DatasetHash: wfManifest.DatasetHash,
                    RubricHash: wfManifest.RubricHash,
                    ScorerHash: wfManifest.ScorerHash,
                    PromptVersion: wfManifest.PromptVersion,
                    PromptHash: finalWirePromptHash,
                    SchemaVersion: wfManifest.SchemaVersion,
                    CanonicalSchemaHash: wfEnvelope.CanonicalSchemaHash,
                    ProviderSchemaHash: finalWireSchemaHash,
                    ContextHash: finalContextHash,
                    StartedAtUtc: recorded?.StartedAtUtc,
                    CompletedAtUtc: recorded?.CompletedAtUtc,
                    TotalLatencyMs: recorded?.TotalLatencyMs,
                    AttemptCount: attemptCount,
                    RetryCount: retryCount,
                    SucceededAfterRetry: passed && retryCount > 0,
                    FailedAfterRetries: !passed && retryCount > 0,
                    FailureClassifications: classifications,
                    V2ResultCodes: v2Codes,
                    Diagnostics: diagnostics,
                    Usage: caseUsage,
                    Attempts: attempts,
                    ValidationSubcodes: passed ? null : recorded?.ValidationSubcodes));
            }

            caseTelemetryList.AddRange(wfCases);
            workflowSummaries.Add(BuildWorkflowSummary(
                workflow,
                armName,
                provider,
                wfManifest.DatasetVersion,
                wfManifest.RubricVersion,
                wfManifest.DatasetHash,
                wfManifest.RubricHash,
                wfManifest.ScorerHash,
                wfManifest.PromptVersion,
                expectedPromptHash,
                wfEnvelope,
                wfCases));
        }

        var totalPlanned = workflowSummaries.Sum(w => w.PlannedCaseCount);
        var totalExecuted = workflowSummaries.Sum(w => w.ExecutedCaseCount);
        var totalMissing = workflowSummaries.Sum(w => w.MissingCaseCount);
        var allAttempts = caseTelemetryList.SelectMany(c => c.Attempts).ToArray();
        var runUsage = AggregateAttempts(allAttempts, totalPlanned, totalExecuted);

        return new BenchmarkRunTelemetry(
            TelemetryVersion: BenchmarkTelemetryVersions.TelemetryVersion,
            BenchmarkVersion: "2",
            SourceRevision: resolvedRevision,
            Arm: armName,
            RepeatIndex: effectiveRepeat,
            CellOrderIndex: effectiveCellOrder,
            StartedAtUtc: collector?.RunStartedAtUtc,
            CompletedAtUtc: collector?.RunCompletedAtUtc,
            TotalDurationMs: collector?.RunDurationMs,
            ProviderEnvelope: envelope,
            PlannedCaseCount: totalPlanned,
            ExecutedCaseCount: totalExecuted,
            MissingCaseCount: totalMissing,
            TotalAttempts: caseTelemetryList.Sum(c => c.AttemptCount),
            TotalRetries: caseTelemetryList.Sum(c => c.RetryCount),
            Usage: runUsage,
            Workflows: workflowSummaries,
            Cases: caseTelemetryList);
    }

    public static BenchmarkRunTelemetry CreateV1(
        BenchmarkReport report,
        BenchmarkTelemetryCollector? collector = null,
        string? sourceRevision = null,
        int repeatIndex = 1)
    {
        var provider = collector?.ProviderSelection ?? report.Provider ?? BenchmarkProviderSelection.Default;
        var resolvedRevision = collector?.SourceRevision ??
            BenchmarkFingerprintCalculator.ResolveSourceRevision(sourceRevision);
        var effectiveRepeat = collector?.RepeatIndex ?? repeatIndex;
        var envelope = BenchmarkFingerprintCalculator.CreateProviderEnvelope(provider, LunaExperimentArm.None);
        var v1Manifest = BenchmarkRunManifestFactory.Create(report with { Provider = provider });

        var recordedByKey = (collector?.GetRecordedCases() ?? [])
            .GroupBy(r => (r.Workflow, r.CaseId))
            .ToDictionary(g => g.Key, g => g.Last());
        var outcomeByKey = report.Cases
            .GroupBy(o => (o.Workflow, o.CaseId))
            .ToDictionary(g => g.Key, g => g.Last());

        var caseTelemetryList = new List<BenchmarkCaseTelemetry>();
        var workflowSummaries = new List<BenchmarkWorkflowTelemetrySummary>();

        foreach (var workflow in new[] { "extraction", "retrieval", "evaluation" })
        {
            var plannedCaseIds = BenchmarkFingerprintCalculator.GetPlannedCaseIds("1", workflow);
            var wfManifest = v1Manifest.Workflows.Single(w => w.Workflow == workflow);
            var wfEnvelope = envelope.Workflows.Single(w => w.Workflow == workflow);
            var expectedPromptHash = BenchmarkFingerprintCalculator.ComputePromptHash(
                BenchmarkFingerprintCalculator.ComputePromptText(workflow, LunaExperimentArm.None));

            var wfCases = new List<BenchmarkCaseTelemetry>(plannedCaseIds.Count);
            foreach (var caseId in plannedCaseIds)
            {
                recordedByKey.TryGetValue((workflow, caseId), out var recorded);
                outcomeByKey.TryGetValue((workflow, caseId), out var v1Outcome);
                var expectedContextHash = BenchmarkFingerprintCalculator.ComputeFixtureCaseContextHash(
                    "1", workflow, caseId, LunaExperimentArm.None);

                if (recorded is null && v1Outcome is null)
                {
                    wfCases.Add(new BenchmarkCaseTelemetry(
                        CaseId: caseId,
                        Workflow: workflow,
                        Arm: BenchmarkFingerprintCalculator.BaselineArm,
                        RepeatIndex: effectiveRepeat,
                        CaseOrderIndex: null,
                        Status: BenchmarkCaseExecutionStatus.Missing,
                        RequestedProvider: provider.ProviderIdentifier,
                        RequestedModel: provider.ModelIdentifier,
                        ReturnedModel: BenchmarkTelemetryVersions.UnknownValue,
                        ModelSnapshot: BenchmarkTelemetryVersions.UnknownValue,
                        SnapshotStatus: BenchmarkSnapshotStatus.Unknown,
                        DatasetHash: v1Manifest.DatasetHash,
                        RubricHash: v1Manifest.RubricHash,
                        ScorerHash: v1Manifest.ScorerHash,
                        PromptVersion: wfManifest.PromptVersion,
                        PromptHash: expectedPromptHash,
                        SchemaVersion: wfManifest.SchemaVersion,
                        CanonicalSchemaHash: wfEnvelope.CanonicalSchemaHash,
                        ProviderSchemaHash: wfEnvelope.ProviderSchemaHash,
                        ContextHash: expectedContextHash,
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
                        Usage: AggregateAttempts([], plannedCases: 1, executedCases: 0),
                        Attempts: []));
                    continue;
                }

                var passed = v1Outcome?.Passed ?? recorded!.Passed;
                var diagnostics = v1Outcome?.Diagnostics ?? recorded?.Diagnostics ??
                    (v1Outcome is not null ? BenchmarkDiagnosticFactory.ForOutcome(v1Outcome) : []);
                var attempts = recorded?.Attempts ??
                    BuildFallbackAttemptsFromV1Outcome(v1Outcome!, provider);
                var attemptCount = recorded is not null
                    ? attempts.Count
                    : Math.Clamp(v1Outcome!.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase);
                var retryCount = Math.Max(0, attemptCount - 1);
                var classifications = ClassifyV1CaseFailures(passed, v1Outcome?.Failures ?? [], diagnostics);
                var (returnedModel, modelSnapshot, snapshotStatus) = ResolveCaseModelSnapshot(
                    attempts,
                    v1Outcome?.ModelSnapshot,
                    provider.ModelIdentifier);

                wfCases.Add(new BenchmarkCaseTelemetry(
                    CaseId: caseId,
                    Workflow: workflow,
                    Arm: BenchmarkFingerprintCalculator.BaselineArm,
                    RepeatIndex: effectiveRepeat,
                    CaseOrderIndex: recorded?.CaseOrderIndex,
                    Status: passed ? BenchmarkCaseExecutionStatus.Passed : BenchmarkCaseExecutionStatus.Failed,
                    RequestedProvider: provider.ProviderIdentifier,
                    RequestedModel: provider.ModelIdentifier,
                    ReturnedModel: returnedModel,
                    ModelSnapshot: modelSnapshot,
                    SnapshotStatus: snapshotStatus,
                    DatasetHash: v1Manifest.DatasetHash,
                    RubricHash: v1Manifest.RubricHash,
                    ScorerHash: v1Manifest.ScorerHash,
                    PromptVersion: wfManifest.PromptVersion,
                    PromptHash: attempts.LastOrDefault(a => a.WirePromptHash is not null)?.WirePromptHash ?? expectedPromptHash,
                    SchemaVersion: wfManifest.SchemaVersion,
                    CanonicalSchemaHash: wfEnvelope.CanonicalSchemaHash,
                    ProviderSchemaHash: attempts.LastOrDefault(a => a.WireSchemaHash is not null)?.WireSchemaHash ?? wfEnvelope.ProviderSchemaHash,
                    ContextHash: attempts.LastOrDefault(a => a.NormalizedContextHash is not null)?.NormalizedContextHash ?? expectedContextHash,
                    StartedAtUtc: recorded?.StartedAtUtc,
                    CompletedAtUtc: recorded?.CompletedAtUtc,
                    TotalLatencyMs: recorded?.TotalLatencyMs,
                    AttemptCount: attemptCount,
                    RetryCount: retryCount,
                    SucceededAfterRetry: passed && retryCount > 0,
                    FailedAfterRetries: !passed && retryCount > 0,
                    FailureClassifications: classifications,
                    V2ResultCodes: [],
                    Diagnostics: diagnostics,
                    Usage: AggregateAttempts(attempts, plannedCases: 1, executedCases: 1),
                    Attempts: attempts,
                    ValidationSubcodes: passed ? null : recorded?.ValidationSubcodes));
            }

            caseTelemetryList.AddRange(wfCases);
            workflowSummaries.Add(BuildWorkflowSummary(
                workflow,
                BenchmarkFingerprintCalculator.BaselineArm,
                provider,
                DatasetVersion: "synthetic-benchmark-v1",
                RubricVersion: "blind-rubric-v1",
                v1Manifest.DatasetHash,
                v1Manifest.RubricHash,
                v1Manifest.ScorerHash,
                wfManifest.PromptVersion,
                expectedPromptHash,
                wfEnvelope,
                wfCases));
        }

        var totalPlanned = workflowSummaries.Sum(w => w.PlannedCaseCount);
        var totalExecuted = workflowSummaries.Sum(w => w.ExecutedCaseCount);
        var totalMissing = workflowSummaries.Sum(w => w.MissingCaseCount);

        return new BenchmarkRunTelemetry(
            TelemetryVersion: BenchmarkTelemetryVersions.TelemetryVersion,
            BenchmarkVersion: "1",
            SourceRevision: resolvedRevision,
            Arm: BenchmarkFingerprintCalculator.BaselineArm,
            RepeatIndex: effectiveRepeat,
            CellOrderIndex: collector?.CellOrderIndex,
            StartedAtUtc: collector?.RunStartedAtUtc,
            CompletedAtUtc: collector?.RunCompletedAtUtc,
            TotalDurationMs: collector?.RunDurationMs,
            ProviderEnvelope: envelope,
            PlannedCaseCount: totalPlanned,
            ExecutedCaseCount: totalExecuted,
            MissingCaseCount: totalMissing,
            TotalAttempts: caseTelemetryList.Sum(c => c.AttemptCount),
            TotalRetries: caseTelemetryList.Sum(c => c.RetryCount),
            Usage: AggregateAttempts(caseTelemetryList.SelectMany(c => c.Attempts).ToArray(), totalPlanned, totalExecuted),
            Workflows: workflowSummaries,
            Cases: caseTelemetryList);
    }

    public static BenchmarkAggregatedTokenUsage AggregateAttempts(
        IReadOnlyList<BenchmarkAttemptTelemetry> attempts,
        int plannedCases,
        int executedCases)
    {
        var missingCases = Math.Max(0, plannedCases - executedCases);
        var totalAttempts = attempts.Count;
        var attemptsWithCompleteCore = attempts.Count(a => a.Usage?.HasCompleteCoreUsage == true);
        var attemptsMissingCore = Math.Max(0, totalAttempts - attemptsWithCompleteCore);

        var (inputSum, inputCount) = SumCategory(attempts, u => u.InputTokens);
        var (uncachedSum, uncachedCount) = SumCategory(attempts, u => u.UncachedInputTokens);
        var (cachedSum, cachedCount) = SumCategory(attempts, u => u.CachedInputTokens);
        var (cacheCreateSum, cacheCreateCount) = SumCategory(attempts, u => u.CacheCreationInputTokens);
        var (outputSum, outputCount) = SumCategory(attempts, u => u.OutputTokens);
        var (reasoningSum, reasoningCount) = SumCategory(attempts, u => u.ReasoningOutputTokens);

        int? totalTokens = null;
        if (inputSum.HasValue && outputSum.HasValue &&
            (long)inputSum.Value + outputSum.Value <= 2_000_000_000L)
        {
            totalTokens = inputSum.Value + outputSum.Value;
        }

        BenchmarkUsageCompleteness status;
        bool isComplete;
        if (missingCases > 0)
        {
            status = BenchmarkUsageCompleteness.IncompleteMissingCases;
            isComplete = false;
        }
        else if (totalAttempts == 0)
        {
            status = BenchmarkUsageCompleteness.NoProviderAttempts;
            isComplete = false;
        }
        else if (inputCount == 0 && outputCount == 0 && cachedCount == 0 && cacheCreateCount == 0 && reasoningCount == 0)
        {
            status = BenchmarkUsageCompleteness.UnknownNoUsageReported;
            isComplete = false;
        }
        else if (attemptsMissingCore > 0)
        {
            status = BenchmarkUsageCompleteness.IncompleteMissingAttemptUsage;
            isComplete = false;
        }
        else
        {
            status = BenchmarkUsageCompleteness.Complete;
            isComplete = true;
        }

        return new BenchmarkAggregatedTokenUsage(
            CompletenessStatus: status,
            IsComplete: isComplete,
            PlannedCases: plannedCases,
            ExecutedCases: executedCases,
            MissingCases: missingCases,
            TotalAttempts: totalAttempts,
            AttemptsWithCompleteCoreUsage: attemptsWithCompleteCore,
            AttemptsMissingCoreUsage: attemptsMissingCore,
            InputTokens: inputSum,
            InputTokensReportedAttempts: inputCount,
            UncachedInputTokens: uncachedSum,
            UncachedInputTokensReportedAttempts: uncachedCount,
            CachedInputTokens: cachedSum,
            CachedInputTokensReportedAttempts: cachedCount,
            CacheCreationInputTokens: cacheCreateSum,
            CacheCreationInputTokensReportedAttempts: cacheCreateCount,
            OutputTokens: outputSum,
            OutputTokensReportedAttempts: outputCount,
            ReasoningOutputTokens: reasoningSum,
            ReasoningOutputTokensReportedAttempts: reasoningCount,
            TotalTokens: totalTokens);
    }

    public static BenchmarkLatencyDistribution ComputeLatencyDistribution(
        IReadOnlyList<double> samples,
        int expectedTotalCount)
    {
        var valid = samples
            .Where(v => double.IsFinite(v) && v is >= 0 and <= 3_600_000)
            .Order()
            .ToArray();
        var missingCount = Math.Max(0, expectedTotalCount - valid.Length);
        if (valid.Length == 0)
        {
            return new BenchmarkLatencyDistribution(
                SampleCount: 0,
                MissingCount: missingCount,
                MinMs: null,
                P50Ms: null,
                P90Ms: null,
                P95Ms: null,
                MaxMs: null,
                MeanMs: null,
                TotalMs: null);
        }

        var total = valid.Sum();
        var mean = total / valid.Length;
        return new BenchmarkLatencyDistribution(
            SampleCount: valid.Length,
            MissingCount: missingCount,
            MinMs: Round(valid[0]),
            P50Ms: Round(Quantile(valid, 0.50)),
            P90Ms: Round(Quantile(valid, 0.90)),
            P95Ms: Round(Quantile(valid, 0.95)),
            MaxMs: Round(valid[^1]),
            MeanMs: Round(mean),
            TotalMs: Round(total));

        static double Quantile(double[] sorted, double p)
        {
            if (sorted.Length == 1)
            {
                return sorted[0];
            }

            var position = p * (sorted.Length - 1);
            var lowerIndex = (int)Math.Floor(position);
            var upperIndex = (int)Math.Ceiling(position);
            if (lowerIndex == upperIndex)
            {
                return sorted[lowerIndex];
            }

            var weight = position - lowerIndex;
            return sorted[lowerIndex] + (sorted[upperIndex] - sorted[lowerIndex]) * weight;
        }

        static double Round(double value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);
    }

    internal static BenchmarkWorkflowTelemetrySummary BuildWorkflowSummary(
        string workflow,
        string armName,
        BenchmarkProviderSelection provider,
        string DatasetVersion,
        string RubricVersion,
        string datasetHash,
        string rubricHash,
        string scorerHash,
        string promptVersion,
        string expectedPromptHash,
        BenchmarkWorkflowEnvelopeDescriptor envelope,
        IReadOnlyList<BenchmarkCaseTelemetry> cases)
    {
        var planned = cases.Count;
        var executedCases = cases.Where(c => c.Status != BenchmarkCaseExecutionStatus.Missing).ToArray();
        var executed = executedCases.Length;
        var missing = planned - executed;
        var passed = executedCases.Count(c => c.Status == BenchmarkCaseExecutionStatus.Passed);
        var failed = executed - passed;

        var completedWithoutProviderFailure = executedCases.Count(c =>
            !c.FailureClassifications.Contains(BenchmarkFailureClassification.Provider) &&
            !c.FailureClassifications.Contains(BenchmarkFailureClassification.Refusal) &&
            !c.FailureClassifications.Contains(BenchmarkFailureClassification.Timeout));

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

        var datedSnapshots = executedCases
            .Where(c => c.SnapshotStatus == BenchmarkSnapshotStatus.DatedSnapshot &&
                        c.ModelSnapshot != BenchmarkTelemetryVersions.UnknownValue)
            .Select(c => c.ModelSnapshot)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var snapshotConsistency = ResolveSnapshotConsistencyStatus(executedCases, datedSnapshots);

        var caseSamples = cases
            .Where(c => c.TotalLatencyMs.HasValue)
            .Select(c => c.TotalLatencyMs!.Value)
            .ToArray();
        var caseLatency = ComputeLatencyDistribution(caseSamples, planned);

        var allAttempts = executedCases.SelectMany(c => c.Attempts).ToArray();
        var totalAttempts = executedCases.Sum(c => c.AttemptCount);
        var attemptSamples = allAttempts
            .Where(a => a.LatencyMs.HasValue)
            .Select(a => a.LatencyMs!.Value)
            .ToArray();
        var attemptLatency = ComputeLatencyDistribution(attemptSamples, totalAttempts);

        var distinctPromptHashes = executedCases
            .Select(c => c.PromptHash)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var observedPromptHash = executedCases.Length == 0
            ? expectedPromptHash
            : distinctPromptHashes.Length == 1 && BenchmarkFingerprintCalculator.IsSafeSha256Hex(distinctPromptHashes[0])
                ? distinctPromptHashes[0]
                : BenchmarkTelemetryVersions.UnknownValue;

        var distinctSchemaHashes = executedCases
            .Select(c => c.ProviderSchemaHash)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var observedSchemaHash = executedCases.Length == 0
            ? envelope.ProviderSchemaHash
            : distinctSchemaHashes.Length == 1 && BenchmarkFingerprintCalculator.IsSafeSha256Hex(distinctSchemaHashes[0])
                ? distinctSchemaHashes[0]
                : BenchmarkTelemetryVersions.UnknownValue;

        var aggregateContextHash = BenchmarkFingerprintCalculator.ComputeAggregateContextHash(
            cases.Select(c => (c.CaseId, c.ContextHash)));

        return new BenchmarkWorkflowTelemetrySummary(
            Workflow: workflow,
            Arm: armName,
            RequestedProvider: provider.ProviderIdentifier,
            RequestedModel: provider.ModelIdentifier,
            ReturnedModels: returnedModels,
            ModelSnapshots: datedSnapshots,
            SnapshotConsistencyStatus: snapshotConsistency,
            DatasetVersion: DatasetVersion,
            RubricVersion: RubricVersion,
            DatasetHash: datasetHash,
            RubricHash: rubricHash,
            ScorerHash: scorerHash,
            PromptVersion: promptVersion,
            PromptHash: observedPromptHash,
            SchemaName: envelope.SchemaName,
            SchemaVersion: envelope.SchemaVersion,
            CanonicalSchemaHash: envelope.CanonicalSchemaHash,
            ProviderSchemaHash: observedSchemaHash,
            AggregateContextHash: aggregateContextHash,
            Envelope: envelope,
            PlannedCaseCount: planned,
            ExecutedCaseCount: executed,
            MissingCaseCount: missing,
            CompletedWithoutProviderFailureCount: completedWithoutProviderFailure,
            PassedCaseCount: passed,
            FailedCaseCount: failed,
            PassRateOverExecuted: executed == 0 ? null : Math.Round((double)passed / executed, 6, MidpointRounding.AwayFromZero),
            PassRateOverPlanned: planned == 0 ? null : Math.Round((double)passed / planned, 6, MidpointRounding.AwayFromZero),
            TotalAttempts: totalAttempts,
            TotalRetries: executedCases.Sum(c => c.RetryCount),
            CasesWithRetries: executedCases.Count(c => c.RetryCount > 0),
            CasesSucceededAfterRetry: executedCases.Count(c => c.SucceededAfterRetry),
            CasesFailedAfterRetries: executedCases.Count(c => c.FailedAfterRetries),
            ValidationFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.Validation)),
            ResponseDecodeFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.ResponseDecode)),
            ProvenanceFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.Provenance)),
            ProviderFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.Provider)),
            RefusalFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.Refusal)),
            TimeoutFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.Timeout)),
            ScorerFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.Scorer)),
            RubricOrAdjudicationFailureCount: executedCases.Count(c =>
                c.FailureClassifications.Contains(BenchmarkFailureClassification.RubricOrAdjudication)),
            CaseLatency: caseLatency,
            AttemptLatency: attemptLatency,
            Usage: AggregateAttempts(allAttempts, planned, executed));
    }

    internal static IReadOnlyList<BenchmarkFailureClassification> ClassifyFromProviderCode(string? code) =>
        code switch
        {
            "provider_refusal" => [BenchmarkFailureClassification.Refusal],
            "provider_timeout" => [BenchmarkFailureClassification.Timeout],
            "response_schema_invalid" =>
            [
                BenchmarkFailureClassification.Validation,
                BenchmarkFailureClassification.ResponseDecode
            ],
            "input_limit_exceeded" or "request_limit_exceeded" or "invalid_input" or "request_budget_exhausted" =>
                [BenchmarkFailureClassification.Validation],
            "provider_unavailable" or "provider_request_failed" or "provider_incomplete" or "response_limit_exceeded" =>
                [BenchmarkFailureClassification.Provider],
            _ => [BenchmarkFailureClassification.Provider]
        };

    internal static IReadOnlyList<BenchmarkFailureClassification> ClassifyV2CaseFailures(
        bool passed,
        IReadOnlyList<BenchmarkV2ResultCode> codes,
        IReadOnlyList<BenchmarkFailureClassification>? exceptionClassifications)
    {
        if (passed)
        {
            return [];
        }

        var set = new HashSet<BenchmarkFailureClassification>();
        if (exceptionClassifications is not null)
        {
            foreach (var item in exceptionClassifications)
            {
                set.Add(item);
            }
        }

        foreach (var code in codes)
        {
            switch (code)
            {
                case BenchmarkV2ResultCode.ContractValidationFailure:
                case BenchmarkV2ResultCode.InvalidReference:
                case BenchmarkV2ResultCode.ApplicationContractFailure:
                    set.Add(BenchmarkFailureClassification.Validation);
                    break;
                case BenchmarkV2ResultCode.InvalidEvidence:
                case BenchmarkV2ResultCode.UnsupportedFactualContent:
                case BenchmarkV2ResultCode.UnsupportedFactualClaim:
                    set.Add(BenchmarkFailureClassification.Provenance);
                    break;
                case BenchmarkV2ResultCode.ScoringFailure:
                    set.Add(BenchmarkFailureClassification.Scorer);
                    break;
                case BenchmarkV2ResultCode.ProviderFailure:
                    if (!set.Contains(BenchmarkFailureClassification.Refusal) &&
                        !set.Contains(BenchmarkFailureClassification.Timeout) &&
                        !set.Contains(BenchmarkFailureClassification.ResponseDecode) &&
                        !set.Contains(BenchmarkFailureClassification.Validation))
                    {
                        set.Add(BenchmarkFailureClassification.Provider);
                    }

                    break;
                default:
                    set.Add(BenchmarkFailureClassification.RubricOrAdjudication);
                    break;
            }
        }

        if (set.Count == 0)
        {
            set.Add(BenchmarkFailureClassification.Provider);
        }

        return set.Order().ToArray();
    }

    internal static IReadOnlyList<BenchmarkFailureClassification> ClassifyV1CaseFailures(
        bool passed,
        IReadOnlyList<BenchmarkFailure> failures,
        IReadOnlyList<BenchmarkDiagnostic> diagnostics)
    {
        if (passed)
        {
            return [];
        }

        var set = new HashSet<BenchmarkFailureClassification>();
        foreach (var diagnostic in diagnostics)
        {
            switch (diagnostic.Code)
            {
                case "provider_refusal":
                    set.Add(BenchmarkFailureClassification.Refusal);
                    break;
                case "provider_timeout":
                    set.Add(BenchmarkFailureClassification.Timeout);
                    break;
                case "response_schema_decode_failure":
                    set.Add(BenchmarkFailureClassification.ResponseDecode);
                    set.Add(BenchmarkFailureClassification.Validation);
                    break;
                case "application_validation_failure":
                    if (diagnostic.ValidationSubcode == "unsupported_factual_claim")
                    {
                        set.Add(BenchmarkFailureClassification.Provenance);
                    }
                    else
                    {
                        set.Add(BenchmarkFailureClassification.Validation);
                    }

                    break;
                case "evidence_provenance_failure":
                    set.Add(BenchmarkFailureClassification.Provenance);
                    break;
                case "semantic_key_disagreement":
                case "adjudicated_scoring_concern":
                    set.Add(BenchmarkFailureClassification.RubricOrAdjudication);
                    break;
                case "provider_unavailable":
                case "provider_request_failed":
                case "provider_failure":
                    set.Add(BenchmarkFailureClassification.Provider);
                    break;
            }
        }

        foreach (var failure in failures)
        {
            switch (failure)
            {
                case BenchmarkFailure.FabricatedSourceReference:
                case BenchmarkFailure.UnsupportedEvidenceAsFact:
                    set.Add(BenchmarkFailureClassification.Provenance);
                    break;
                case BenchmarkFailure.MateriallyIncorrectAnswerClassifiedFullyCorrect:
                    set.Add(BenchmarkFailureClassification.RubricOrAdjudication);
                    break;
                case BenchmarkFailure.ApplicationValidationFailure:
                    set.Add(BenchmarkFailureClassification.Validation);
                    break;
                case BenchmarkFailure.ProviderFailure:
                    if (!set.Contains(BenchmarkFailureClassification.Refusal) &&
                        !set.Contains(BenchmarkFailureClassification.Timeout) &&
                        !set.Contains(BenchmarkFailureClassification.ResponseDecode))
                    {
                        set.Add(BenchmarkFailureClassification.Provider);
                    }

                    break;
            }
        }

        if (set.Count == 0)
        {
            set.Add(BenchmarkFailureClassification.RubricOrAdjudication);
        }

        return set.Order().ToArray();
    }

    private static IReadOnlyList<BenchmarkDiagnostic> BuildV2Diagnostics(
        bool passed,
        IReadOnlyList<BenchmarkV2ResultCode> codes,
        IReadOnlyList<BenchmarkDiagnostic>? recordedDiagnostics)
    {
        if (passed)
        {
            return [];
        }

        if (recordedDiagnostics is { Count: > 0 } &&
            !(codes.Count == 1 && codes[0] == BenchmarkV2ResultCode.ScoringFailure))
        {
            return recordedDiagnostics;
        }

        var list = new List<BenchmarkDiagnostic>();
        foreach (var code in codes)
        {
            list.Add(code switch
            {
                BenchmarkV2ResultCode.ContractValidationFailure or
                BenchmarkV2ResultCode.InvalidReference or
                BenchmarkV2ResultCode.ApplicationContractFailure =>
                    new BenchmarkDiagnostic(
                        BenchmarkDiagnosticFactory.CurrentVersion,
                        BenchmarkDiagnosticStage.ApplicationValidation,
                        BenchmarkDiagnosticCategory.ApplicationValidationFailure,
                        "application_validation_failure",
                        "contract_violation"),
                BenchmarkV2ResultCode.InvalidEvidence or
                BenchmarkV2ResultCode.UnsupportedFactualContent or
                BenchmarkV2ResultCode.UnsupportedFactualClaim =>
                    new BenchmarkDiagnostic(
                        BenchmarkDiagnosticFactory.CurrentVersion,
                        BenchmarkDiagnosticStage.EvidenceValidation,
                        BenchmarkDiagnosticCategory.EvidenceProvenanceFailure,
                        "evidence_provenance_failure",
                        null),
                BenchmarkV2ResultCode.ProviderFailure =>
                    BenchmarkDiagnosticFactory.ForProviderCode(null),
                _ => BenchmarkDiagnosticFactory.ForAdjudicatedScoringConcern()
            });
        }

        return list;
    }

    internal static IReadOnlyList<BenchmarkAttemptTelemetry> BuildFallbackAttemptsFromV2Outcome(
        BenchmarkV2CaseOutcome outcome,
        BenchmarkProviderSelection provider)
    {
        var count = Math.Clamp(outcome.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase);
        if (count == 0)
        {
            return [];
        }

        var list = new List<BenchmarkAttemptTelemetry>(count);
        for (var i = 1; i <= count; i++)
        {
            var isFinal = i == count;
            var (returnedModel, snapshot, status) = isFinal
                ? BenchmarkFingerprintCalculator.ClassifyModelSnapshot(outcome.ModelSnapshot, provider.ModelIdentifier)
                : (BenchmarkTelemetryVersions.UnknownValue, BenchmarkTelemetryVersions.UnknownValue, BenchmarkSnapshotStatus.Unknown);

            var usage = isFinal && outcome.ProviderUsage is { } pu
                ? SanitizeBasicUsage(pu)
                : null;

            var attemptOutcome = isFinal
                ? (outcome.ResultCodes.Contains(BenchmarkV2ResultCode.ProviderFailure)
                    ? BenchmarkAttemptOutcome.ProviderRequestFailed
                    : BenchmarkAttemptOutcome.Succeeded)
                : BenchmarkAttemptOutcome.TransientHttpFailure;

            list.Add(new BenchmarkAttemptTelemetry(
                AttemptNumber: i,
                IsRetry: i > 1,
                RetriedAfterAttempt: !isFinal,
                RequestedProvider: provider.ProviderIdentifier,
                RequestedModel: provider.ModelIdentifier,
                ReturnedModel: returnedModel,
                ModelSnapshot: snapshot,
                SnapshotStatus: status,
                StartedAtUtc: null,
                CompletedAtUtc: null,
                LatencyMs: null,
                HttpStatusCode: null,
                Outcome: attemptOutcome,
                DiagnosticCode: attemptOutcome == BenchmarkAttemptOutcome.Succeeded ? null : "provider_failure",
                Usage: usage));
        }

        return list;
    }

    private static IReadOnlyList<BenchmarkAttemptTelemetry> BuildFallbackAttemptsFromV1Outcome(
        BenchmarkCaseOutcome outcome,
        BenchmarkProviderSelection provider)
    {
        var count = Math.Clamp(outcome.AttemptCount, 0, BenchmarkExecutionLimits.MaximumAttemptsPerCase);
        if (count == 0)
        {
            return [];
        }

        var list = new List<BenchmarkAttemptTelemetry>(count);
        for (var i = 1; i <= count; i++)
        {
            var isFinal = i == count;
            var (returnedModel, snapshot, status) = isFinal
                ? BenchmarkFingerprintCalculator.ClassifyModelSnapshot(outcome.ModelSnapshot, provider.ModelIdentifier)
                : (BenchmarkTelemetryVersions.UnknownValue, BenchmarkTelemetryVersions.UnknownValue, BenchmarkSnapshotStatus.Unknown);

            var usage = isFinal && outcome.ProviderUsage is { } pu
                ? SanitizeBasicUsage(pu)
                : null;

            list.Add(new BenchmarkAttemptTelemetry(
                AttemptNumber: i,
                IsRetry: i > 1,
                RetriedAfterAttempt: !isFinal,
                RequestedProvider: provider.ProviderIdentifier,
                RequestedModel: provider.ModelIdentifier,
                ReturnedModel: returnedModel,
                ModelSnapshot: snapshot,
                SnapshotStatus: status,
                StartedAtUtc: null,
                CompletedAtUtc: null,
                LatencyMs: null,
                HttpStatusCode: null,
                Outcome: isFinal && !outcome.Failures.Contains(BenchmarkFailure.ProviderFailure)
                    ? BenchmarkAttemptOutcome.Succeeded
                    : BenchmarkAttemptOutcome.ProviderRequestFailed,
                DiagnosticCode: isFinal && !outcome.Failures.Contains(BenchmarkFailure.ProviderFailure)
                    ? null
                    : "provider_failure",
                Usage: usage));
        }

        return list;
    }

    private static BenchmarkDetailedTokenUsage? SanitizeBasicUsage(BenchmarkTokenUsage usage)
    {
        var input = usage.InputTokens is >= 0 and <= 10_000_000 ? usage.InputTokens : null;
        var output = usage.OutputTokens is >= 0 and <= 10_000_000 ? usage.OutputTokens : null;
        if (input is null && output is null)
        {
            return null;
        }

        return new BenchmarkDetailedTokenUsage(
            InputTokens: input,
            UncachedInputTokens: null,
            CachedInputTokens: null,
            CacheCreationInputTokens: null,
            OutputTokens: output,
            ReasoningOutputTokens: null,
            TotalTokens: input.HasValue && output.HasValue ? input.Value + output.Value : null);
    }

    private static (string ReturnedModel, string ModelSnapshot, BenchmarkSnapshotStatus Status) ResolveCaseModelSnapshot(
        IReadOnlyList<BenchmarkAttemptTelemetry> attempts,
        string? fallbackModelSnapshot,
        string expectedModelIdentifier)
    {
        for (var index = attempts.Count - 1; index >= 0; index--)
        {
            if (attempts[index].ReturnedModel != BenchmarkTelemetryVersions.UnknownValue)
            {
                return (
                    attempts[index].ReturnedModel,
                    attempts[index].ModelSnapshot,
                    attempts[index].SnapshotStatus);
            }
        }

        return BenchmarkFingerprintCalculator.ClassifyModelSnapshot(fallbackModelSnapshot, expectedModelIdentifier);
    }

    private static string ResolveSnapshotConsistencyStatus(
        IReadOnlyList<BenchmarkCaseTelemetry> executedCases,
        IReadOnlyList<string> datedSnapshots)
    {
        if (executedCases.Count == 0)
        {
            return BenchmarkTelemetryVersions.UnknownValue;
        }

        var hasUndated = executedCases.Any(c => c.SnapshotStatus == BenchmarkSnapshotStatus.UndatedModelIdentifier);
        var hasUnknown = executedCases.Any(c => c.SnapshotStatus == BenchmarkSnapshotStatus.Unknown);

        if (datedSnapshots.Count == 0)
        {
            return hasUndated ? "undated_identifier_only" : BenchmarkTelemetryVersions.UnknownValue;
        }

        if (datedSnapshots.Count > 1)
        {
            return "multiple_dated_snapshots";
        }

        return hasUndated || hasUnknown ? "mixed_dated_and_unknown" : "single_dated_snapshot";
    }

    private static string[] GetSelectedWorkflows(BenchmarkWorkflowSelection selection) => selection switch
    {
        BenchmarkWorkflowSelection.All => ["extraction", "retrieval", "evaluation"],
        BenchmarkWorkflowSelection.Extraction => ["extraction"],
        BenchmarkWorkflowSelection.Retrieval => ["retrieval"],
        BenchmarkWorkflowSelection.Evaluation => ["evaluation"],
        _ => throw new ArgumentOutOfRangeException(nameof(selection))
    };

    private static BenchmarkV2RunManifest CreateFullPlannedV2Manifest(
        IReadOnlyList<string> workflows,
        LunaExperimentArm arm)
    {
        var placeholderOutcomes = workflows
            .SelectMany(workflow => BenchmarkFingerprintCalculator.GetPlannedCaseIds("2", workflow)
                .Select(caseId => new BenchmarkV2CaseOutcome(caseId, workflow, false, [], [], 0)))
            .ToArray();
        return BenchmarkV2RunManifestFactory.Create(placeholderOutcomes, arm);
    }

    private static (int? Sum, int ReportedAttempts) SumCategory(
        IReadOnlyList<BenchmarkAttemptTelemetry> attempts,
        Func<BenchmarkDetailedTokenUsage, int?> selector)
    {
        long sum = 0;
        var count = 0;
        foreach (var attempt in attempts)
        {
            if (attempt.Usage is { } usage && selector(usage) is { } value && value is >= 0 and <= 10_000_000)
            {
                sum += value;
                count++;
            }
        }

        if (count == 0 || sum > int.MaxValue)
        {
            return (null, 0);
        }

        return ((int)sum, count);
    }
}
