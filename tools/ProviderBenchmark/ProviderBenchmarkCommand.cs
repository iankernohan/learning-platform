using System.Globalization;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.ImageTextExtraction;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Infrastructure.ImageTextExtraction;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace ProviderBenchmark;

public static class ProviderBenchmarkCommand
{
    private const int MaxCompareFiles = 1_000;
    private const long MaxCompareFileBytes = 10L * 1024 * 1024;

    private static readonly string[] RunModeOptions =
    [
        "--provider",
        "--model",
        "--benchmark-version",
        "--experiment",
        "--workflow",
        "--source-revision",
        "--repeat-index",
        "--independent-authorization",
        "--disclosure-verified",
        "--data-transmission-approved",
        "--provider-controls-verified",
        "--confirm-synthetic-only"
    ];

    private static readonly string[] CompareModeOptions =
    [
        "--input-dir",
        "--left-provider",
        "--right-provider",
        "--planned-repeats",
        "--extraction-margin",
        "--retrieval-margin",
        "--evaluation-margin",
        "--include-estimated-cost"
    ];

    private static readonly string[] ImageTextSpikeModeOptions =
    [
        "--input-dir",
        "--provider",
        "--model",
        "--live",
        "--reasoning-efforts",
        "--details",
        "--data-transmission-approved",
        "--provider-controls-verified"
    ];

    private static readonly string[] KnownOptions =
    [
        "--mode",
        .. RunModeOptions,
        .. CompareModeOptions,
        .. ImageTextSpikeModeOptions
    ];

    private static readonly HashSet<string> SupportedCompareExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log",
        ".jsonl",
        ".txt"
    };

    private static readonly BenchmarkRateCard[] DocumentedOfficialRateCards =
    [
        new BenchmarkRateCard(
            ProviderIdentifier: BenchmarkProviders.OpenAi,
            ModelIdentifier: BenchmarkModels.Gpt6Luna,
            EffectiveDate: new DateOnly(2026, 11, 16),
            SourceKind: BenchmarkRateSourceKind.OfficialPublishedPricing,
            InputUsdPerMillionTokens: 0.10m,
            OutputUsdPerMillionTokens: 0.50m,
            SourceReference: "openai-pricing-2026-11-16",
            CachedInputUsdPerMillionTokens: 0.01m,
            StandardTierMaxInputTokens: 272_000),
        new BenchmarkRateCard(
            ProviderIdentifier: BenchmarkProviders.Anthropic,
            ModelIdentifier: BenchmarkModels.ClaudeHaiku55,
            EffectiveDate: new DateOnly(2026, 11, 16),
            SourceKind: BenchmarkRateSourceKind.OfficialPublishedPricing,
            InputUsdPerMillionTokens: 0.10m,
            OutputUsdPerMillionTokens: 0.50m,
            SourceReference: "anthropic-pricing-2026-11-16",
            StandardTierMaxInputTokens: 100_000)
    ];

    public static Task<int> RunAsync(string[] args) =>
        RunAsync(args, Console.Out, Console.Error, Environment.GetEnvironmentVariable);

    internal static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<string, string?> getEnvironmentVariable,
        Func<string, HttpMessageHandler>? createInnerHandler = null)
    {
        if (!TryParse(args, out var options, out var providerSelection, out var repeatIndex, out var compareRequest, out var imageTextSpikeOptions, out var parseError))
        {
            WriteStop(error, parseError);
            return 2;
        }

        var mode = options["--mode"];
        if (mode == "preflight")
        {
            WriteExecutionPlan(output, options, providerSelection, repeatIndex);
            return 0;
        }

        if (mode == "compare")
        {
            return RunCompare(compareRequest!, output, error);
        }

        if (mode == "image-text-spike")
        {
            return await RunImageTextSpikeAsync(
                imageTextSpikeOptions!,
                options,
                output,
                error,
                getEnvironmentVariable,
                createInnerHandler);
        }

        if (mode != "live-synthetic" ||
            !IsTrue(options, "--independent-authorization") ||
            !IsTrue(options, "--disclosure-verified") ||
            !IsTrue(options, "--data-transmission-approved") ||
            !IsTrue(options, "--provider-controls-verified") ||
            !IsTrue(options, "--confirm-synthetic-only"))
        {
            WriteStop(error, "Live execution requires independent authorization and every operational safeguard confirmation.");
            return 2;
        }

        var apiKeyVariable = providerSelection.ProviderIdentifier == BenchmarkProviders.Anthropic
            ? "ANTHROPIC_API_KEY"
            : "OPENAI_API_KEY";
        var apiKey = getEnvironmentVariable(apiKeyVariable);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            WriteStop(error, $"Live execution requires {apiKeyVariable} in the process environment.");
            return 2;
        }

        var experiment = ParseExperiment(options.GetValueOrDefault("--experiment"));
        var sourceRevision = options.GetValueOrDefault("--source-revision");
        var telemetryCollector = new BenchmarkTelemetryCollector(
            TimeProvider.System,
            providerSelection,
            experiment,
            sourceRevision,
            repeatIndex);
        Func<string, HttpMessageHandler> handlerFactory = createInnerHandler ?? (_ => new HttpClientHandler());
        using var knowledgeClient = telemetryCollector.CreateHttpClient("extraction", handlerFactory("extraction"));
        using var retrievalClient = telemetryCollector.CreateHttpClient("retrieval", handlerFactory("retrieval"));
        using var evaluationClient = telemetryCollector.CreateHttpClient("evaluation", handlerFactory("evaluation"));

        var (knowledgeProcessor, retrievalItemGenerator, answerEvaluator) = CreateProviders(
            providerSelection,
            apiKey,
            knowledgeClient,
            retrievalClient,
            evaluationClient);

        var runner = new BenchmarkRunner(
            knowledgeProcessor,
            retrievalItemGenerator,
            answerEvaluator,
            experiment,
            providerSelection,
            telemetryCollector,
            TimeProvider.System,
            sourceRevision);

        if (options.GetValueOrDefault("--benchmark-version", "v1") == "v2")
        {
            var selection = ParseWorkflowSelection(options.GetValueOrDefault("--workflow", "all"));
            var v2Report = await runner.RunV2Async(selection, CancellationToken.None);
            BenchmarkV2ReportWriter.Write(v2Report, output);
            return 0;
        }

        var report = await runner.RunAsync(CancellationToken.None);
        BenchmarkReportWriter.Write(report, output);
        return report.Passed ? 0 : 1;
    }

    private static int RunCompare(
        CompareCliRequest request,
        TextWriter output,
        TextWriter error)
    {
        if (!Directory.Exists(request.InputDirectory))
        {
            WriteStop(error, "Compare mode requires an existing --input-dir containing sanitized telemetry_v2_1= run logs.");
            return 2;
        }

        var files = Directory.EnumerateFiles(request.InputDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => SupportedCompareExtensions.Contains(Path.GetExtension(path)))
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToArray();

        if (files.Length == 0)
        {
            WriteStop(error, "No .log, .jsonl, or .txt files were found in --input-dir.");
            return 2;
        }

        if (files.Length > MaxCompareFiles)
        {
            WriteStop(error, $"Compare mode supports at most {MaxCompareFiles} files in --input-dir.");
            return 2;
        }

        var leftRuns = new List<BenchmarkRunTelemetry>();
        var rightRuns = new List<BenchmarkRunTelemetry>();
        var seenCells = new HashSet<(string Provider, string Arm, int RepeatIndex)>();

        foreach (var file in files)
        {
            var info = new FileInfo(file);
            if (info.Length > MaxCompareFileBytes)
            {
                WriteStop(error, "Input file exceeds the maximum supported compare log size.");
                return 2;
            }

            foreach (var rawLine in File.ReadLines(file))
            {
                var line = rawLine.Trim().TrimStart('\uFEFF').TrimStart();
                if (!line.StartsWith(BenchmarkTelemetrySerializer.LinePrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!BenchmarkTelemetrySerializer.TryDeserializeStrict(line, out var telemetry) || telemetry is null)
                {
                    WriteStop(error, "Malformed or unsupported telemetry_v2_1= line encountered in --input-dir.");
                    return 2;
                }

                var providerId = telemetry.ProviderEnvelope.ProviderIdentifier;
                if (!string.Equals(providerId, request.LeftProvider, StringComparison.Ordinal) &&
                    !string.Equals(providerId, request.RightProvider, StringComparison.Ordinal))
                {
                    WriteStop(error, "Telemetry run provider does not match --left-provider or --right-provider.");
                    return 2;
                }

                if (!seenCells.Add((providerId, telemetry.Arm, telemetry.RepeatIndex)))
                {
                    WriteStop(error, "Duplicate telemetry run detected for the same provider, arm, and repeat index.");
                    return 2;
                }

                if (string.Equals(providerId, request.LeftProvider, StringComparison.Ordinal))
                {
                    leftRuns.Add(telemetry);
                }
                else
                {
                    rightRuns.Add(telemetry);
                }
            }
        }

        if (leftRuns.Count == 0 && rightRuns.Count == 0)
        {
            WriteStop(error, "No sanitized telemetry_v2_1= lines were found in --input-dir.");
            return 2;
        }

        BenchmarkProviderSelection.TryResolve(request.LeftProvider, null, out var expectedLeft, out _);
        BenchmarkProviderSelection.TryResolve(request.RightProvider, null, out var expectedRight, out _);

        var comparisonOptions = new BenchmarkComparisonOptions(
            PlannedRepeats: request.PlannedRepeats,
            ExtractionImprovementMargin: request.ExtractionMargin,
            RetrievalNonInferiorityMargin: request.RetrievalMargin,
            EvaluationNonInferiorityMargin: request.EvaluationMargin,
            RateCards: request.IncludeEstimatedCost ? DocumentedOfficialRateCards : null,
            ExpectedLeftProvider: expectedLeft,
            ExpectedRightProvider: expectedRight);

        var report = BenchmarkComparisonEngine.Compare(leftRuns, rightRuns, comparisonOptions);
        BenchmarkComparisonReportWriter.Write(report, output);
        return 0;
    }

    private static (IKnowledgeProcessor Knowledge, IRetrievalItemGenerator Retrieval, IAnswerEvaluator Evaluation) CreateProviders(
        BenchmarkProviderSelection providerSelection,
        string apiKey,
        HttpClient knowledgeClient,
        HttpClient retrievalClient,
        HttpClient evaluationClient)
    {
        if (providerSelection.ProviderIdentifier == BenchmarkProviders.Anthropic)
        {
            var knowledgeOptions = new AnthropicBenchmarkProviderOptions(
                DataTransmissionApproved: true,
                ProviderControlsVerified: true,
                MaxInputBytes: BenchmarkExecutionLimits.MaximumInputBytesPerAttempt,
                MaxOutputTokens: BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
                MaxRequestBytes: BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
                MaxResponseBytes: BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt,
                MaxRequestsPerProcess: BenchmarkScoring.ExtractionCaseCount *
                    BenchmarkExecutionLimits.MaximumAttemptsPerCase,
                MaxRetries: BenchmarkExecutionLimits.MaximumRetriesPerCase,
                RequestTimeoutSeconds: 20);
            var retrievalOptions = knowledgeOptions with
            {
                MaxRequestsPerProcess = BenchmarkScoring.RetrievalCaseCount *
                    BenchmarkExecutionLimits.MaximumAttemptsPerCase
            };
            var evaluationOptions = knowledgeOptions with
            {
                MaxRequestsPerProcess = BenchmarkScoring.EvaluationCaseCount *
                    BenchmarkExecutionLimits.MaximumAttemptsPerCase
            };
            return (
                new AnthropicKnowledgeProcessor(knowledgeClient, apiKey, knowledgeOptions),
                new AnthropicRetrievalItemGenerator(retrievalClient, apiKey, retrievalOptions),
                new AnthropicAnswerEvaluator(evaluationClient, apiKey, evaluationOptions));
        }

        var openAiKnowledgeOptions = new OpenAiKnowledgeProcessorOptions(
            DataTransmissionApproved: true,
            ProviderControlsVerified: true,
            MaxInputBytes: BenchmarkExecutionLimits.MaximumInputBytesPerAttempt,
            MaxOutputTokens: BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            MaxRequestBytes: BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            MaxResponseBytes: BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt,
            MaxRequestsPerProcess: BenchmarkScoring.ExtractionCaseCount *
                BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            MaxRetries: BenchmarkExecutionLimits.MaximumRetriesPerCase,
            RequestTimeoutSeconds: 20);
        var openAiRetrievalOptions = new OpenAiRetrievalItemGeneratorOptions(
            true,
            true,
            BenchmarkExecutionLimits.MaximumInputBytesPerAttempt,
            BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt,
            BenchmarkScoring.RetrievalCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            BenchmarkExecutionLimits.MaximumRetriesPerCase,
            20);
        var openAiEvaluationOptions = new OpenAiAnswerEvaluatorOptions(
            true,
            true,
            BenchmarkExecutionLimits.MaximumInputBytesPerAttempt,
            BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt,
            BenchmarkScoring.EvaluationCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            BenchmarkExecutionLimits.MaximumRetriesPerCase,
            20);

        return (
            new OpenAiKnowledgeProcessor(knowledgeClient, apiKey, openAiKnowledgeOptions),
            new OpenAiRetrievalItemGenerator(retrievalClient, apiKey, openAiRetrievalOptions),
            new OpenAiAnswerEvaluator(evaluationClient, apiKey, openAiEvaluationOptions));
    }

    private static async Task<int> RunImageTextSpikeAsync(
        ImageTextSpikeOptions spikeOptions,
        IReadOnlyDictionary<string, string> options,
        TextWriter output,
        TextWriter error,
        Func<string, string?> getEnvironmentVariable,
        Func<string, HttpMessageHandler>? createInnerHandler)
    {
        if (spikeOptions.Provider == "fake" && spikeOptions.Live)
        {
            WriteStop(error, "Live execution requires --provider openai.");
            return 2;
        }

        string apiKey;
        if (spikeOptions.Provider == "openai")
        {
            if (!spikeOptions.Live ||
                !IsTrue(options, "--data-transmission-approved") ||
                !IsTrue(options, "--provider-controls-verified"))
            {
                WriteStop(error, "Live OpenAI image-text spike requires --live true, --data-transmission-approved true, and --provider-controls-verified true.");
                return 2;
            }

            var envApiKey = getEnvironmentVariable("OPENAI_API_KEY");
            if (string.IsNullOrWhiteSpace(envApiKey))
            {
                WriteStop(error, "Live execution requires OPENAI_API_KEY in the process environment.");
                return 2;
            }

            apiKey = envApiKey;
        }
        else
        {
            apiKey = "synthetic-fake-key";
        }

        try
        {
            var report = await ImageTextSpikeRunner.RunAsync(
                spikeOptions,
                apiKey,
                createInnerHandler,
                CancellationToken.None);
            ImageTextSpikeRunner.WriteReport(report, output);
            return report.PassedCalls == report.TotalCalls ? 0 : 1;
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or InvalidOperationException or InvalidImageFileException)
        {
            WriteStop(error, ex.Message);
            return 2;
        }
    }

    private static bool TryParse(
        string[] args,
        out Dictionary<string, string> options,
        out BenchmarkProviderSelection providerSelection,
        out int repeatIndex,
        out CompareCliRequest? compareRequest,
        out ImageTextSpikeOptions? imageTextSpikeOptions,
        out string error)
    {
        options = new Dictionary<string, string>(StringComparer.Ordinal);
        providerSelection = BenchmarkProviderSelection.Default;
        repeatIndex = 1;
        compareRequest = null;
        imageTextSpikeOptions = null;
        error = "Invalid arguments. Use --mode preflight, --mode live-synthetic, --mode compare, or --mode image-text-spike with supported options.";
        if (args.Length % 2 != 0)
        {
            return false;
        }

        for (var index = 0; index < args.Length; index += 2)
        {
            if (!KnownOptions.Contains(args[index], StringComparer.Ordinal) ||
                !options.TryAdd(args[index], args[index + 1]))
            {
                return false;
            }
        }

        if (!options.TryGetValue("--mode", out var mode) ||
            mode is not ("preflight" or "live-synthetic" or "compare" or "image-text-spike"))
        {
            return false;
        }

        if (mode == "compare")
        {
            return TryParseCompareOptions(options, out compareRequest, out error);
        }

        if (mode == "image-text-spike")
        {
            return TryParseImageTextSpikeOptions(options, out imageTextSpikeOptions, out error);
        }

        if (options.Keys.Any(key =>
                CompareModeOptions.Contains(key, StringComparer.Ordinal) ||
                (ImageTextSpikeModeOptions.Contains(key, StringComparer.Ordinal) &&
                 !RunModeOptions.Contains(key, StringComparer.Ordinal))))
        {
            return false;
        }

        if (!BenchmarkProviderSelection.TryResolve(
                options.GetValueOrDefault("--provider"),
                options.GetValueOrDefault("--model"),
                out providerSelection,
                out var providerError))
        {
            error = providerError;
            return false;
        }

        if (options.TryGetValue("--source-revision", out var sourceRevision) &&
            !BenchmarkFingerprintCalculator.IsSafeGitRevision(sourceRevision))
        {
            error = "Invalid --source-revision value. Expected a 7-64 character hexadecimal Git commit SHA.";
            return false;
        }

        if (options.TryGetValue("--repeat-index", out var repeatIndexText) &&
            !TryParseRepeatCount(repeatIndexText, out repeatIndex))
        {
            error = "Invalid --repeat-index value. Expected an integer between 1 and 1000.";
            return false;
        }

        var version = options.GetValueOrDefault("--benchmark-version", "v1");
        var workflow = options.GetValueOrDefault("--workflow", "all").ToLowerInvariant();
        return version is "v1" or "v2" &&
            (!options.TryGetValue("--experiment", out var experiment) ||
             (version == "v2" && experiment is LunaContextExperimentHandler.InstructionsVersion
                 or LunaContextExperimentHandler.ReducedContextVersion)) &&
            workflow is "all" or "extraction" or "retrieval" or "evaluation" &&
            (version == "v2" || workflow == "all");
    }

    private static bool TryParseImageTextSpikeOptions(
        IReadOnlyDictionary<string, string> options,
        out ImageTextSpikeOptions? spikeOptions,
        out string error)
    {
        spikeOptions = null;
        error = "Invalid image-text-spike arguments.";

        if (options.Keys.Any(key => key != "--mode" && !ImageTextSpikeModeOptions.Contains(key, StringComparer.Ordinal)))
        {
            error = "Unsupported option for --mode image-text-spike.";
            return false;
        }

        if (!options.TryGetValue("--input-dir", out var inputDirectory) ||
            string.IsNullOrWhiteSpace(inputDirectory))
        {
            error = "Image-text spike requires --input-dir pointing to a folder of sample note images.";
            return false;
        }

        var provider = options.GetValueOrDefault("--provider", "fake").Trim().ToLowerInvariant();
        if (provider is not ("fake" or "openai"))
        {
            error = "Invalid --provider value for image-text-spike. Expected 'fake' or 'openai'.";
            return false;
        }

        var live = false;
        if (options.TryGetValue("--live", out var liveText))
        {
            if (string.Equals(liveText, "true", StringComparison.OrdinalIgnoreCase))
            {
                live = true;
            }
            else if (!string.Equals(liveText, "false", StringComparison.OrdinalIgnoreCase))
            {
                error = "Invalid --live value. Expected 'true' or 'false'.";
                return false;
            }
        }

        var model = options.GetValueOrDefault("--model", OpenAiImageTextExtractor.Model).Trim();
        if (string.IsNullOrWhiteSpace(model) ||
            model.Length > 100 ||
            !model.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.'))
        {
            error = "Invalid --model identifier.";
            return false;
        }

        var efforts = ParseCsvList(options.GetValueOrDefault("--reasoning-efforts", "none,low"));
        if (efforts.Count == 0 || efforts.Any(e => e is not ("none" or "minimal" or "low" or "medium" or "high")))
        {
            error = "Invalid --reasoning-efforts value. Expected comma-separated values from: none, minimal, low, medium, high.";
            return false;
        }

        var details = ParseCsvList(options.GetValueOrDefault("--details", "low,high,auto"));
        if (details.Count == 0 || details.Any(d => d is not ("low" or "high" or "auto")))
        {
            error = "Invalid --details value. Expected comma-separated values from: low, high, auto.";
            return false;
        }

        spikeOptions = new ImageTextSpikeOptions(
            InputDirectory: inputDirectory,
            Provider: provider,
            Live: live,
            Model: model,
            ReasoningEfforts: efforts,
            ImageDetails: details);
        error = string.Empty;
        return true;
    }

    private static IReadOnlyList<string> ParseCsvList(string raw) =>
        raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(item => item.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static bool TryParseCompareOptions(
        IReadOnlyDictionary<string, string> options,
        out CompareCliRequest? compareRequest,
        out string error)
    {
        compareRequest = null;
        error = "Invalid compare arguments.";

        if (options.Keys.Any(key =>
                RunModeOptions.Contains(key, StringComparer.Ordinal) ||
                (ImageTextSpikeModeOptions.Contains(key, StringComparer.Ordinal) &&
                 !CompareModeOptions.Contains(key, StringComparer.Ordinal))))
        {
            error = "Compare mode does not accept execution options such as --provider, --model, --experiment, or live safeguard flags.";
            return false;
        }

        if (!options.TryGetValue("--input-dir", out var inputDirectory) ||
            string.IsNullOrWhiteSpace(inputDirectory))
        {
            error = "Compare mode requires --input-dir pointing to saved telemetry_v2_1= logs.";
            return false;
        }

        var leftProvider = options.GetValueOrDefault("--left-provider", BenchmarkProviders.Anthropic);
        var rightProvider = options.GetValueOrDefault("--right-provider", BenchmarkProviders.OpenAi);
        if (!IsSupportedProvider(leftProvider) ||
            !IsSupportedProvider(rightProvider) ||
            string.Equals(leftProvider, rightProvider, StringComparison.Ordinal))
        {
            error = "Compare mode requires distinct supported --left-provider and --right-provider values ('openai' and 'anthropic').";
            return false;
        }

        int? plannedRepeats = null;
        if (options.TryGetValue("--planned-repeats", out var plannedRepeatsText))
        {
            if (!TryParseRepeatCount(plannedRepeatsText, out var parsedRepeats))
            {
                error = "Invalid --planned-repeats value. Expected an integer between 1 and 1000.";
                return false;
            }

            plannedRepeats = parsedRepeats;
        }

        if (!TryParseOptionalMargin(options, "--extraction-margin", out var extractionMargin, out error) ||
            !TryParseOptionalMargin(options, "--retrieval-margin", out var retrievalMargin, out error) ||
            !TryParseOptionalMargin(options, "--evaluation-margin", out var evaluationMargin, out error))
        {
            return false;
        }

        var includeEstimatedCost = false;
        if (options.TryGetValue("--include-estimated-cost", out var includeCostText))
        {
            if (string.Equals(includeCostText, "true", StringComparison.OrdinalIgnoreCase))
            {
                includeEstimatedCost = true;
            }
            else if (!string.Equals(includeCostText, "false", StringComparison.OrdinalIgnoreCase))
            {
                error = "Invalid --include-estimated-cost value. Expected 'true' or 'false'.";
                return false;
            }
        }

        compareRequest = new CompareCliRequest(
            InputDirectory: inputDirectory,
            LeftProvider: leftProvider,
            RightProvider: rightProvider,
            PlannedRepeats: plannedRepeats,
            ExtractionMargin: extractionMargin,
            RetrievalMargin: retrievalMargin,
            EvaluationMargin: evaluationMargin,
            IncludeEstimatedCost: includeEstimatedCost);
        error = string.Empty;
        return true;
    }

    private static bool IsSupportedProvider(string value) =>
        value is BenchmarkProviders.OpenAi or BenchmarkProviders.Anthropic;

    private static bool TryParseRepeatCount(string value, out int parsed) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed) &&
        parsed is >= 1 and <= 1_000;

    private static bool TryParseOptionalMargin(
        IReadOnlyDictionary<string, string> options,
        string optionName,
        out double? margin,
        out string error)
    {
        margin = null;
        error = string.Empty;
        if (!options.TryGetValue(optionName, out var raw))
        {
            return true;
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
            !double.IsFinite(parsed) ||
            parsed is <= 0.0 or > 1.0)
        {
            error = $"Invalid {optionName} value. Expected a number in (0, 1].";
            return false;
        }

        margin = parsed;
        return true;
    }

    private static BenchmarkWorkflowSelection ParseWorkflowSelection(string workflow) =>
        workflow.ToLowerInvariant() switch
        {
            "all" => BenchmarkWorkflowSelection.All,
            "extraction" => BenchmarkWorkflowSelection.Extraction,
            "retrieval" => BenchmarkWorkflowSelection.Retrieval,
            "evaluation" => BenchmarkWorkflowSelection.Evaluation,
            _ => throw new ArgumentOutOfRangeException(nameof(workflow))
        };

    private static LunaExperimentArm ParseExperiment(string? experiment) => experiment switch
    {
        null => LunaExperimentArm.None,
        LunaContextExperimentHandler.InstructionsVersion => LunaExperimentArm.InstructionsOnly,
        LunaContextExperimentHandler.ReducedContextVersion => LunaExperimentArm.InstructionsAndReducedContext,
        _ => throw new ArgumentOutOfRangeException(nameof(experiment))
    };

    private static bool IsTrue(IReadOnlyDictionary<string, string> options, string key) =>
        options.TryGetValue(key, out var value) &&
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static void WriteExecutionPlan(
        TextWriter output,
        IReadOnlyDictionary<string, string> options,
        BenchmarkProviderSelection providerSelection,
        int repeatIndex)
    {
        output.WriteLine(
            $"execution_plan provider={providerSelection.ProviderIdentifier} " +
            $"model={providerSelection.ModelIdentifier} " +
            $"schema_envelope={providerSelection.SchemaEnvelopeMode} " +
            $"benchmark_version={options.GetValueOrDefault("--benchmark-version", "v1")} " +
            $"workflow={options.GetValueOrDefault("--workflow", "all")} " +
            $"experiment={options.GetValueOrDefault("--experiment", "none")} " +
            $"repeat_index={repeatIndex} " +
            $"maximum_retries_per_case={BenchmarkExecutionLimits.MaximumRetriesPerCase} " +
            $"maximum_attempts_per_case={BenchmarkExecutionLimits.MaximumAttemptsPerCase} " +
            $"request_timeout_seconds=20 " +
            $"maximum_input_bytes_per_attempt={BenchmarkExecutionLimits.MaximumInputBytesPerAttempt} " +
            $"maximum_request_bytes_per_attempt={BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt} " +
            $"maximum_response_bytes_per_attempt={BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt} " +
            $"maximum_output_tokens_per_attempt={BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt} " +
            "status=not_started");
    }

    private static void WriteStop(TextWriter error, string reason) =>
        error.WriteLine($"benchmark_stopped reason={reason}");

    private sealed record CompareCliRequest(
        string InputDirectory,
        string LeftProvider,
        string RightProvider,
        int? PlannedRepeats,
        double? ExtractionMargin,
        double? RetrievalMargin,
        double? EvaluationMargin,
        bool IncludeEstimatedCost);
}
