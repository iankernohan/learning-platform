using System.Globalization;
using System.Net.Http;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.ReviewSessions;
using PersonalLearning.Infrastructure.RetrievalItems;

namespace ProviderBenchmark;

public static class ProviderBenchmarkCommand
{
    private static readonly string[] KnownOptions =
    [
        "--mode",
        "--benchmark-version",
        "--experiment",
        "--workflow",
        "--input-usd-per-million",
        "--output-usd-per-million",
        "--rates-verified-on",
        "--remaining-budget-usd",
        "--independent-authorization",
        "--provider-hard-limit-verified",
        "--disclosure-verified",
        "--data-transmission-approved",
        "--provider-controls-verified",
        "--confirm-synthetic-only"
    ];

    public static async Task<int> RunAsync(string[] args)
    {
        if (!TryParse(args, out var options))
        {
            WriteStop("Invalid arguments. Use --mode preflight or --mode live-synthetic with all required values.");
            return 2;
        }

        if (!TryReadDecimal(options, "--input-usd-per-million", out var inputRate) ||
            !TryReadDecimal(options, "--output-usd-per-million", out var outputRate) ||
            !TryReadDecimal(options, "--remaining-budget-usd", out var remaining) ||
            !DateOnly.TryParseExact(
                options.GetValueOrDefault("--rates-verified-on"),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var ratesVerifiedOn))
        {
            WriteStop("Preflight requires positive rates, verified remaining headroom, and a rate verification date.");
            return 2;
        }

        var todayUtc = DateOnly.FromDateTime(DateTime.UtcNow);
        var preflight = BenchmarkCostPreflight.Evaluate(
            inputRate,
            outputRate,
            ratesVerifiedOn,
            remaining,
            todayUtc);
        WritePreflight(preflight, ratesVerifiedOn);
        if (!preflight.Allowed)
        {
            WriteStop(preflight.StopReason!);
            return 2;
        }

        var mode = options["--mode"];
        if (mode == "preflight")
        {
            return 0;
        }

        if (mode != "live-synthetic" ||
            !IsTrue(options, "--independent-authorization") ||
            !IsTrue(options, "--provider-hard-limit-verified") ||
            !IsTrue(options, "--disclosure-verified") ||
            !IsTrue(options, "--data-transmission-approved") ||
            !IsTrue(options, "--provider-controls-verified") ||
            !IsTrue(options, "--confirm-synthetic-only"))
        {
            WriteStop("Live execution requires independent authorization and every operational safeguard confirmation.");
            return 2;
        }

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            WriteStop("Live execution requires OPENAI_API_KEY in the process environment.");
            return 2;
        }

        var experiment = ParseExperiment(options.GetValueOrDefault("--experiment"));
        using var knowledgeClient = CreateProviderClient("extraction", experiment);
        using var retrievalClient = CreateProviderClient("retrieval", experiment);
        using var evaluationClient = CreateProviderClient("evaluation", experiment);
        var knowledgeOptions = new OpenAiKnowledgeProcessorOptions(
            DataTransmissionApproved: true,
            ProviderControlsVerified: true,
            MaxInputBytes: 131_072,
            MaxOutputTokens: BenchmarkCostPreflight.MaximumOutputTokensPerAttempt,
            MaxRequestBytes: BenchmarkCostPreflight.MaximumRequestBytesPerAttempt,
            MaxResponseBytes: 262_144,
            MaxRequestsPerProcess: BenchmarkScoring.ExtractionCaseCount *
                BenchmarkCostPreflight.MaximumAttemptsPerCase,
            MaxRetries: BenchmarkCostPreflight.MaximumRetriesPerCase,
            RequestTimeoutSeconds: 20);
        var retrievalOptions = new OpenAiRetrievalItemGeneratorOptions(
            true,
            true,
            131_072,
            BenchmarkCostPreflight.MaximumOutputTokensPerAttempt,
            BenchmarkCostPreflight.MaximumRequestBytesPerAttempt,
            262_144,
            BenchmarkScoring.RetrievalCaseCount * BenchmarkCostPreflight.MaximumAttemptsPerCase,
            BenchmarkCostPreflight.MaximumRetriesPerCase,
            20);
        var evaluationOptions = new OpenAiAnswerEvaluatorOptions(
            true,
            true,
            131_072,
            BenchmarkCostPreflight.MaximumOutputTokensPerAttempt,
            BenchmarkCostPreflight.MaximumRequestBytesPerAttempt,
            262_144,
            BenchmarkScoring.EvaluationCaseCount * BenchmarkCostPreflight.MaximumAttemptsPerCase,
            BenchmarkCostPreflight.MaximumRetriesPerCase,
            20);

        var runner = new BenchmarkRunner(
            new OpenAiKnowledgeProcessor(knowledgeClient, apiKey, knowledgeOptions),
            new OpenAiRetrievalItemGenerator(retrievalClient, apiKey, retrievalOptions),
            new OpenAiAnswerEvaluator(evaluationClient, apiKey, evaluationOptions),
            experiment);

        if (options.GetValueOrDefault("--benchmark-version", "v1") == "v2")
        {
            var selection = ParseWorkflowSelection(options.GetValueOrDefault("--workflow", "all"));
            var v2Report = await runner.RunV2Async(selection, CancellationToken.None);
            BenchmarkV2ReportWriter.Write(v2Report, Console.Out);
            return 0;
        }

        var report = await runner.RunAsync(CancellationToken.None);
        BenchmarkReportWriter.Write(report, Console.Out);
        return report.Passed ? 0 : 1;
    }

    private static HttpClient CreateProviderClient(string workflow, LunaExperimentArm experiment) =>
        new(experiment != LunaExperimentArm.None
            ? new LunaContextExperimentHandler(workflow, experiment, new HttpClientHandler())
            : new HttpClientHandler(), disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

    private static bool TryParse(string[] args, out Dictionary<string, string> options)
    {
        options = new Dictionary<string, string>(StringComparer.Ordinal);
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

        var version = options.GetValueOrDefault("--benchmark-version", "v1");
        var workflow = options.GetValueOrDefault("--workflow", "all").ToLowerInvariant();
        return options.TryGetValue("--mode", out var mode) &&
            mode is "preflight" or "live-synthetic" &&
            version is "v1" or "v2" &&
            (!options.TryGetValue("--experiment", out var experiment) ||
             (version == "v2" && experiment is LunaContextExperimentHandler.InstructionsVersion
                 or LunaContextExperimentHandler.ReducedContextVersion)) &&
            workflow is "all" or "extraction" or "retrieval" or "evaluation" &&
            (version == "v2" || workflow == "all") &&
            HasRequiredPreflightOptions(options);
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

    private static bool HasRequiredPreflightOptions(IReadOnlyDictionary<string, string> options) =>
        options.ContainsKey("--input-usd-per-million") &&
        options.ContainsKey("--output-usd-per-million") &&
        options.ContainsKey("--rates-verified-on") &&
        options.ContainsKey("--remaining-budget-usd");

    private static bool TryReadDecimal(
        IReadOnlyDictionary<string, string> options,
        string key,
        out decimal value) =>
        decimal.TryParse(
            options.GetValueOrDefault(key),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value);

    private static bool IsTrue(IReadOnlyDictionary<string, string> options, string key) =>
        options.TryGetValue(key, out var value) &&
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static void WritePreflight(CostPreflightResult result, DateOnly ratesVerifiedOn)
    {
        Console.WriteLine(
            $"preflight model=gpt-6-luna rates_verified_on={ratesVerifiedOn:yyyy-MM-dd} " +
            $"calls={result.LogicalCalls} max_attempts={result.MaximumAttempts} " +
            $"input_usd_per_million={result.InputUsdPerMillion.ToString("0.########", CultureInfo.InvariantCulture)} " +
            $"output_usd_per_million={result.OutputUsdPerMillion.ToString("0.########", CultureInfo.InvariantCulture)} " +
            $"input_tokens_per_attempt<={result.MaximumInputTokensPerAttempt} " +
            $"output_tokens_per_attempt<={result.MaximumOutputTokensPerAttempt} " +
            $"estimated_maximum_usd={result.EstimatedMaximumCostUsd.ToString("0.000000", CultureInfo.InvariantCulture)} " +
            $"remaining_usd={result.RemainingBudgetUsd.ToString("0.00", CultureInfo.InvariantCulture)} " +
            $"status={(result.Allowed ? "allowed" : "blocked")}");
    }

    private static void WriteStop(string reason) =>
        Console.Error.WriteLine($"benchmark_stopped reason={reason}");
}
