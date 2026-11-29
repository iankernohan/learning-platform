using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace ProviderBenchmark;

public static class BenchmarkFingerprintCalculator
{
    public const string BaselineArm = "baseline";

    private static readonly HashSet<string> AllowedStrippedKeywords = new(StringComparer.Ordinal)
    {
        "minimum",
        "maximum",
        "exclusiveMinimum",
        "exclusiveMaximum",
        "multipleOf",
        "minLength",
        "maxLength",
        "maxItems",
        "minItems"
    };

    private static readonly HashSet<string> KnownSafeCaseIds = BuildKnownSafeCaseIds();

    public static string FormatArm(LunaExperimentArm arm) => arm switch
    {
        LunaExperimentArm.None => BaselineArm,
        LunaExperimentArm.InstructionsOnly => LunaContextExperimentHandler.InstructionsVersion,
        LunaExperimentArm.InstructionsAndReducedContext => LunaContextExperimentHandler.ReducedContextVersion,
        _ => BenchmarkTelemetryVersions.UnknownValue
    };

    public static bool TryParseArm(string? value, out LunaExperimentArm arm)
    {
        switch (value)
        {
            case null:
            case BaselineArm:
                arm = LunaExperimentArm.None;
                return true;
            case LunaContextExperimentHandler.InstructionsVersion:
                arm = LunaExperimentArm.InstructionsOnly;
                return true;
            case LunaContextExperimentHandler.ReducedContextVersion:
                arm = LunaExperimentArm.InstructionsAndReducedContext;
                return true;
            default:
                arm = LunaExperimentArm.None;
                return false;
        }
    }

    public static string ResolveSourceRevision(string? explicitRevision = null)
    {
        if (explicitRevision is not null)
        {
            return IsSafeGitRevision(explicitRevision)
                ? explicitRevision.ToLowerInvariant()
                : BenchmarkTelemetryVersions.UnknownValue;
        }

        var infoVersion = typeof(BenchmarkFingerprintCalculator).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrEmpty(infoVersion))
        {
            var plusIndex = infoVersion.IndexOf('+', StringComparison.Ordinal);
            if (plusIndex >= 0 && plusIndex + 1 < infoVersion.Length)
            {
                var candidate = infoVersion[(plusIndex + 1)..];
                var separator = candidate.IndexOfAny(['.', '-', ' ']);
                if (separator >= 0)
                {
                    candidate = candidate[..separator];
                }

                if (IsSafeGitRevision(candidate))
                {
                    return candidate.ToLowerInvariant();
                }
            }
        }

        return BenchmarkTelemetryVersions.UnknownValue;
    }

    public static bool IsSafeGitRevision(string? value) =>
        !string.IsNullOrEmpty(value) &&
        value.Length is >= 7 and <= 64 &&
        value.All(Uri.IsHexDigit);

    public static bool IsSafeSha256Hex(string? value) =>
        !string.IsNullOrEmpty(value) &&
        value.Length == 64 &&
        value.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    public static bool IsKnownSafeCaseId(string? caseId) =>
        !string.IsNullOrEmpty(caseId) && KnownSafeCaseIds.Contains(caseId);

    public static (string ReturnedModel, string ModelSnapshot, BenchmarkSnapshotStatus Status) ClassifyModelSnapshot(
        string? rawReturnedModel,
        string expectedModelIdentifier)
    {
        if (!BenchmarkProviderSelection.IsSafeModelIdentifier(rawReturnedModel, expectedModelIdentifier))
        {
            return (
                BenchmarkTelemetryVersions.UnknownValue,
                BenchmarkTelemetryVersions.UnknownValue,
                BenchmarkSnapshotStatus.Unknown);
        }

        var safeModel = rawReturnedModel!;
        if (string.Equals(safeModel, expectedModelIdentifier, StringComparison.Ordinal))
        {
            return (
                safeModel,
                BenchmarkTelemetryVersions.UnknownValue,
                BenchmarkSnapshotStatus.UndatedModelIdentifier);
        }

        var suffix = safeModel[(expectedModelIdentifier.Length + 1)..];
        if (HasValidDatePrefix(suffix))
        {
            return (safeModel, safeModel, BenchmarkSnapshotStatus.DatedSnapshot);
        }

        return (
            safeModel,
            BenchmarkTelemetryVersions.UnknownValue,
            BenchmarkSnapshotStatus.UndatedModelIdentifier);
    }

    public static string ComputePromptVersion(string workflow, LunaExperimentArm arm)
    {
        var baseVersion = workflow switch
        {
            "extraction" => KnowledgeExtractionWorkflowSpec.PromptVersion,
            "retrieval" => RetrievalGenerationWorkflowSpec.PromptVersion,
            "evaluation" => AnswerEvaluationWorkflowSpec.PromptVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(workflow))
        };

        return LunaContextExperimentHandler.VersionFor(arm, workflow) is { } suffix
            ? $"{baseVersion}+{suffix}"
            : baseVersion;
    }

    public static string ComputePromptText(string workflow, LunaExperimentArm arm)
    {
        var basePrompt = workflow switch
        {
            "extraction" => KnowledgeExtractionWorkflowSpec.SystemPrompt,
            "retrieval" => RetrievalGenerationWorkflowSpec.SystemPrompt,
            "evaluation" => AnswerEvaluationWorkflowSpec.SystemPrompt,
            _ => throw new ArgumentOutOfRangeException(nameof(workflow))
        };

        if (arm is LunaExperimentArm.InstructionsOnly or LunaExperimentArm.InstructionsAndReducedContext)
        {
            return NormalizeLineEndings(basePrompt + "\n" + LunaContextExperimentHandler.GetInstructions(workflow));
        }

        return NormalizeLineEndings(basePrompt);
    }

    public static string ComputePromptHash(string promptText) =>
        Sha256Hex(Encoding.UTF8.GetBytes(NormalizeLineEndings(promptText)));

    public static string ComputeSchemaHash(JsonElement schema) =>
        Sha256Hex(CanonicalizeJsonElement(schema));

    public static string ComputeCanonicalSchemaHash(string workflow) =>
        ComputeSchemaHash(GetCanonicalSchema(workflow));

    public static string ComputeProviderSchemaHash(string workflow, BenchmarkProviderSelection provider) =>
        provider.ProviderIdentifier == BenchmarkProviders.Anthropic
            ? ComputeSchemaHash(GetAnthropicAdaptedSchema(workflow).Schema)
            : ComputeCanonicalSchemaHash(workflow);

    public static string ComputeNormalizedContextHash(string workflow, string projectedUserJson)
    {
        using var document = JsonDocument.Parse(projectedUserJson);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return BenchmarkTelemetryVersions.UnknownValue;
        }

        if (workflow == "retrieval")
        {
            return Sha256Hex(CanonicalizeRetrievalProjection(root));
        }

        return Sha256Hex(CanonicalizeJsonElement(root));
    }

    public static string ComputeFixtureCaseContextHash(
        string benchmarkVersion,
        string workflow,
        string caseId,
        LunaExperimentArm arm)
    {
        try
        {
            if (benchmarkVersion == "2")
            {
                return workflow switch
                {
                    "extraction" when SyntheticExtractionBenchmarkV2.Cases
                        .FirstOrDefault(c => c.Id == caseId) is { } extCase =>
                        ComputeNormalizedContextHash(
                            "extraction",
                            KnowledgeExtractionWorkflowSpec.CreateUserContent(
                                new KnowledgeExtractionRequest(Guid.Empty, extCase.Source, null, null))),
                    "retrieval" when RetrievalGenerationBenchmarkV2.Cases
                        .FirstOrDefault(c => c.Id == caseId) is { } retCase =>
                        ComputeRetrievalRequestContextHash(retCase.Request, arm),
                    "evaluation" when AnswerEvaluationBenchmarkV2.Cases
                        .FirstOrDefault(c => c.Id == caseId) is { } evalCase =>
                        ComputeNormalizedContextHash(
                            "evaluation",
                            AnswerEvaluationWorkflowSpec.CreateUserContent(
                                AnswerEvaluationWorkflowSpec.ProjectInput(evalCase.Input, allowFollowUp: false))),
                    _ => BenchmarkTelemetryVersions.UnknownValue
                };
            }

            if (benchmarkVersion == "1")
            {
                return workflow switch
                {
                    "extraction" when SyntheticBenchmarkCases.Extraction
                        .FirstOrDefault(c => c.Id == caseId) is { } extCase =>
                        ComputeNormalizedContextHash(
                            "extraction",
                            KnowledgeExtractionWorkflowSpec.CreateUserContent(extCase.Request)),
                    "retrieval" when SyntheticBenchmarkCases.Retrieval
                        .FirstOrDefault(c => c.Id == caseId) is { } retCase =>
                        ComputeRetrievalRequestContextHash(retCase.Request, arm),
                    "evaluation" when SyntheticBenchmarkCases.Evaluation
                        .FirstOrDefault(c => c.Id == caseId) is { } evalCase =>
                        ComputeNormalizedContextHash(
                            "evaluation",
                            AnswerEvaluationWorkflowSpec.CreateUserContent(
                                AnswerEvaluationWorkflowSpec.ProjectInput(evalCase.Input, allowFollowUp: false))),
                    _ => BenchmarkTelemetryVersions.UnknownValue
                };
            }
        }
        catch
        {
            return BenchmarkTelemetryVersions.UnknownValue;
        }

        return BenchmarkTelemetryVersions.UnknownValue;
    }

    public static string ComputeAggregateContextHash(IEnumerable<(string CaseId, string ContextHash)> caseContexts)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartArray();
        foreach (var (caseId, contextHash) in caseContexts)
        {
            writer.WriteStartObject();
            writer.WriteString("caseId", caseId);
            writer.WriteString("contextHash", contextHash);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.Flush();
        return Sha256Hex(stream.ToArray());
    }

    public static BenchmarkProviderEnvelopeDescriptor CreateProviderEnvelope(
        BenchmarkProviderSelection provider,
        LunaExperimentArm arm,
        int extractionMaxRequests = BenchmarkScoring.ExtractionCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
        int retrievalMaxRequests = BenchmarkScoring.RetrievalCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
        int evaluationMaxRequests = BenchmarkScoring.EvaluationCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
        int callDeadlineSeconds = 20)
    {
        var isAnthropic = provider.ProviderIdentifier == BenchmarkProviders.Anthropic;
        var apiSettings = isAnthropic
            ? new BenchmarkApiSettingsDescriptor(
                Endpoint: AnthropicBenchmarkTransport.MessagesEndpoint.ToString(),
                ApiSurface: "anthropic-messages",
                ApiVersion: AnthropicBenchmarkTransport.ApiVersion,
                Region: BenchmarkTelemetryVersions.UnknownValue,
                RequestWrapper: "messages-top-level-system-user-output-config-json-schema",
                SamplingConfiguration: "provider-defaults",
                Store: null,
                StoreSettingStatus: "unsupported_by_api",
                Temperature: null,
                TemperatureStatus: "unsupported_in_api_version_2026_10_21",
                TopP: null,
                TopK: null,
                Seed: null,
                ReasoningOrThinkingSetting: "provider_default_adaptive_thinking_medium",
                OutputTokenParameter: "max_tokens",
                OutputTokenSemantics: "includes_adaptive_thinking_and_text_tokens_capped_at_2048")
            : new BenchmarkApiSettingsDescriptor(
                Endpoint: "https://api.openai.com/v1/responses",
                ApiSurface: "openai-responses",
                ApiVersion: "unversioned-v1",
                Region: BenchmarkTelemetryVersions.UnknownValue,
                RequestWrapper: "responses-input-system-user-strict-json-schema",
                SamplingConfiguration: "provider-defaults",
                Store: false,
                StoreSettingStatus: "explicit_false",
                Temperature: null,
                TemperatureStatus: "provider_default_omitted",
                TopP: null,
                TopK: null,
                Seed: null,
                ReasoningOrThinkingSetting: "provider_default_omitted",
                OutputTokenParameter: "max_output_tokens",
                OutputTokenSemantics: "includes_output_and_reasoning_tokens_capped_at_2048");

        var bounds = new BenchmarkExecutionBoundsDescriptor(
            MaximumInputBytesPerAttempt: BenchmarkExecutionLimits.MaximumInputBytesPerAttempt,
            MaximumRequestBytesPerAttempt: BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            MaximumResponseBytesPerAttempt: BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt,
            MaximumOutputTokensPerAttempt: BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            MaximumRetriesPerCase: BenchmarkExecutionLimits.MaximumRetriesPerCase,
            MaximumAttemptsPerCase: BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            RetryDelayMilliseconds: 200,
            CallDeadlineSeconds: callDeadlineSeconds,
            CallDeadlineScope: "per-logical-call-shared-across-retries",
            ExtractionMaxRequestsPerProcess: extractionMaxRequests,
            RetrievalMaxRequestsPerProcess: retrievalMaxRequests,
            EvaluationMaxRequestsPerProcess: evaluationMaxRequests);

        string[] unknownOrUnpinned = isAnthropic
            ?
            [
                "region_not_pinned",
                "model_identifier_undated",
                "adaptive_thinking_token_subcount_unreported"
            ]
            :
            [
                "region_not_pinned",
                "sampling_parameters_provider_default",
                "model_alias_requested_without_pinned_date"
            ];

        var workflows = new[]
        {
            CreateWorkflowEnvelope("extraction", provider, arm),
            CreateWorkflowEnvelope("retrieval", provider, arm),
            CreateWorkflowEnvelope("evaluation", provider, arm)
        };

        return new BenchmarkProviderEnvelopeDescriptor(
            provider.ProviderIdentifier,
            provider.ModelIdentifier,
            provider.SchemaEnvelopeMode,
            apiSettings,
            bounds,
            unknownOrUnpinned,
            workflows);
    }

    public static BenchmarkWorkflowEnvelopeDescriptor CreateWorkflowEnvelope(
        string workflow,
        BenchmarkProviderSelection provider,
        LunaExperimentArm arm)
    {
        var isAnthropic = provider.ProviderIdentifier == BenchmarkProviders.Anthropic;
        var (schemaName, schemaVersion, validatorName, projectionMode, usesRandomAliases) = workflow switch
        {
            "extraction" => (
                KnowledgeExtractionWorkflowSpec.SchemaName,
                KnowledgeExtractionVersions.Current,
                nameof(KnowledgeExtractionValidator),
                "untrusted-source-text-only",
                false),
            "retrieval" => (
                RetrievalGenerationWorkflowSpec.SchemaName,
                RetrievalItemGenerationVersions.Current,
                nameof(RetrievalItemGenerationValidator),
                arm == LunaExperimentArm.InstructionsAndReducedContext
                    ? "aliased-approved-knowledge-without-concept-evidence"
                    : "aliased-approved-knowledge",
                true),
            "evaluation" => (
                AnswerEvaluationWorkflowSpec.SchemaName,
                AnswerEvaluationValidator.CurrentContractVersion,
                nameof(AnswerEvaluationValidator),
                "untrusted-evaluation-context",
                false),
            _ => throw new ArgumentOutOfRangeException(nameof(workflow))
        };

        var canonicalHash = ComputeCanonicalSchemaHash(workflow);
        if (!isAnthropic)
        {
            return new BenchmarkWorkflowEnvelopeDescriptor(
                workflow,
                schemaName,
                schemaVersion,
                provider.SchemaEnvelopeMode,
                canonicalHash,
                canonicalHash,
                MatchesCanonicalSchema: true,
                StrippedConstraintCount: 0,
                StrippedConstraints: [],
                AuthoritativeLocalValidator: validatorName,
                ContextProjectionMode: projectionMode,
                UsesPerCallRandomAliases: usesRandomAliases);
        }

        var adapted = GetAnthropicAdaptedSchema(workflow);
        var providerHash = ComputeSchemaHash(adapted.Schema);
        var sanitizedStripped = adapted.StrippedConstraints
            .Where(IsSafeStrippedConstraint)
            .ToArray();
        return new BenchmarkWorkflowEnvelopeDescriptor(
            workflow,
            schemaName,
            schemaVersion,
            provider.SchemaEnvelopeMode,
            canonicalHash,
            providerHash,
            MatchesCanonicalSchema: string.Equals(canonicalHash, providerHash, StringComparison.Ordinal),
            StrippedConstraintCount: sanitizedStripped.Length,
            StrippedConstraints: sanitizedStripped,
            AuthoritativeLocalValidator: validatorName,
            ContextProjectionMode: projectionMode,
            UsesPerCallRandomAliases: usesRandomAliases);
    }

    public static bool IsSafeStrippedConstraint(AnthropicStrippedConstraint? constraint) =>
        constraint is not null &&
        !string.IsNullOrEmpty(constraint.JsonPath) &&
        constraint.JsonPath.Length <= 200 &&
        constraint.JsonPath[0] == '$' &&
        constraint.JsonPath.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '$' or '.' or '_' or '[' or ']') &&
        AllowedStrippedKeywords.Contains(constraint.Keyword) &&
        !string.IsNullOrEmpty(constraint.RemovedValue) &&
        constraint.RemovedValue.Length <= 32 &&
        decimal.TryParse(
            constraint.RemovedValue,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out _);

    public static IReadOnlyList<string> GetPlannedCaseIds(string benchmarkVersion, string workflow) =>
        benchmarkVersion == "2"
            ? workflow switch
            {
                "extraction" => SyntheticExtractionBenchmarkV2.Cases.Select(c => c.Id).ToArray(),
                "retrieval" => RetrievalGenerationBenchmarkV2.Cases.Select(c => c.Id).ToArray(),
                "evaluation" => AnswerEvaluationBenchmarkV2.Cases.Select(c => c.Id).ToArray(),
                _ => []
            }
            : workflow switch
            {
                "extraction" => SyntheticBenchmarkCases.Extraction.Select(c => c.Id).ToArray(),
                "retrieval" => SyntheticBenchmarkCases.Retrieval.Select(c => c.Id).ToArray(),
                "evaluation" => SyntheticBenchmarkCases.Evaluation.Select(c => c.Id).ToArray(),
                _ => []
            };

    internal static string Sha256Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string ComputeRetrievalRequestContextHash(
        RetrievalItemGenerationRequest request,
        LunaExperimentArm arm)
    {
        var projection = RetrievalGenerationWorkflowSpec.CreateProjection(request);
        var json = projection.ProjectionJson;
        if (arm == LunaExperimentArm.InstructionsAndReducedContext)
        {
            var node = JsonNode.Parse(json)!.AsObject();
            foreach (var concept in node["concepts"]!.AsArray())
            {
                concept!.AsObject().Remove("evidence");
            }

            json = node.ToJsonString();
        }

        return ComputeNormalizedContextHash("retrieval", json);
    }

    private static byte[] CanonicalizeRetrievalProjection(JsonElement root)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        var aliasMap = new Dictionary<string, string>(StringComparer.Ordinal);
        writer.WriteStartObject();

        writer.WritePropertyName("concepts");
        writer.WriteStartArray();
        if (root.TryGetProperty("concepts", out var concepts) && concepts.ValueKind == JsonValueKind.Array)
        {
            var conceptIndex = 0;
            foreach (var concept in concepts.EnumerateArray())
            {
                var rawAlias = concept.TryGetProperty("alias", out var aliasProp) &&
                    aliasProp.ValueKind == JsonValueKind.String
                        ? aliasProp.GetString() ?? string.Empty
                        : string.Empty;
                var normalizedAlias = $"c-{conceptIndex++}";
                if (!string.IsNullOrEmpty(rawAlias))
                {
                    aliasMap[rawAlias] = normalizedAlias;
                }

                writer.WriteStartObject();
                writer.WriteString("alias", normalizedAlias);
                foreach (var prop in concept.EnumerateObject())
                {
                    if (string.Equals(prop.Name, "alias", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    writer.WritePropertyName(prop.Name);
                    WriteCanonicalElement(writer, prop.Value);
                }

                writer.WriteEndObject();
            }
        }

        writer.WriteEndArray();

        writer.WritePropertyName("relationships");
        writer.WriteStartArray();
        if (root.TryGetProperty("relationships", out var relationships) &&
            relationships.ValueKind == JsonValueKind.Array)
        {
            var relationshipIndex = 0;
            foreach (var relationship in relationships.EnumerateArray())
            {
                var normalizedRelAlias = $"r-{relationshipIndex++}";
                writer.WriteStartObject();
                writer.WriteString("alias", normalizedRelAlias);
                foreach (var prop in relationship.EnumerateObject())
                {
                    if (string.Equals(prop.Name, "alias", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if ((string.Equals(prop.Name, "fromConceptAlias", StringComparison.Ordinal) ||
                         string.Equals(prop.Name, "toConceptAlias", StringComparison.Ordinal)) &&
                        prop.Value.ValueKind == JsonValueKind.String &&
                        prop.Value.GetString() is { } endpointAlias &&
                        aliasMap.TryGetValue(endpointAlias, out var mappedEndpoint))
                    {
                        writer.WriteString(prop.Name, mappedEndpoint);
                        continue;
                    }

                    writer.WritePropertyName(prop.Name);
                    WriteCanonicalElement(writer, prop.Value);
                }

                writer.WriteEndObject();
            }
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] CanonicalizeJsonElement(JsonElement element)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);
        WriteCanonicalElement(writer, element);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteCanonicalElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in element.EnumerateObject())
                {
                    writer.WritePropertyName(prop.Name);
                    WriteCanonicalElement(writer, prop.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonicalElement(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    private static JsonElement GetCanonicalSchema(string workflow) => workflow switch
    {
        "extraction" => KnowledgeExtractionWorkflowSpec.CanonicalSchema,
        "retrieval" => RetrievalGenerationWorkflowSpec.CanonicalSchema,
        "evaluation" => AnswerEvaluationWorkflowSpec.CanonicalSchema,
        _ => throw new ArgumentOutOfRangeException(nameof(workflow))
    };

    private static AnthropicAdaptedSchema GetAnthropicAdaptedSchema(string workflow) => workflow switch
    {
        "extraction" => AnthropicKnowledgeProcessor.AdaptedSchema,
        "retrieval" => AnthropicRetrievalItemGenerator.AdaptedSchema,
        "evaluation" => AnthropicAnswerEvaluator.AdaptedSchema,
        _ => throw new ArgumentOutOfRangeException(nameof(workflow))
    };

    private static bool HasValidDatePrefix(string suffix)
    {
        if (suffix.Length >= 10 &&
            DateOnly.TryParseExact(
                suffix[..10],
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _) &&
            (suffix.Length == 10 || suffix[10] is '-' or '_' or '.'))
        {
            return true;
        }

        if (suffix.Length >= 8 &&
            DateOnly.TryParseExact(
                suffix[..8],
                "yyyyMMdd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _) &&
            (suffix.Length == 8 || suffix[8] is '-' or '_' or '.'))
        {
            return true;
        }

        return false;
    }

    private static string NormalizeLineEndings(string value) =>
        value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal);

    private static HashSet<string> BuildKnownSafeCaseIds()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in SyntheticBenchmarkCases.AllCaseIds)
        {
            ids.Add(id);
        }

        foreach (var testCase in SyntheticExtractionBenchmarkV2.Cases)
        {
            ids.Add(testCase.Id);
        }

        foreach (var testCase in RetrievalGenerationBenchmarkV2.Cases)
        {
            ids.Add(testCase.Id);
        }

        foreach (var testCase in AnswerEvaluationBenchmarkV2.Cases)
        {
            ids.Add(testCase.Id);
        }

        foreach (var testCase in SyntheticProviderBenchmarkHoldoutV1.ExtractionCases)
        {
            ids.Add(testCase.Id);
        }

        foreach (var testCase in SyntheticProviderBenchmarkHoldoutV1.RetrievalCases)
        {
            ids.Add(testCase.Id);
        }

        foreach (var testCase in SyntheticProviderBenchmarkHoldoutV1.EvaluationCases)
        {
            ids.Add(testCase.Id);
        }

        return ids;
    }
}
