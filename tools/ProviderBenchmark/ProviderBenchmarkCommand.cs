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
        "--independent-authorization",
        "--disclosure-verified",
        "--data-transmission-approved",
        "--provider-controls-verified",
        "--confirm-synthetic-only"
    ];

    public static async Task<int> RunAsync(string[] args)
    {
        if (!TryParse(args, out var options))
        {
            WriteStop("Invalid arguments. Use --mode preflight or --mode live-synthetic with supported options.");
            return 2;
        }

        var mode = options["--mode"];
        if (mode == "preflight")
        {
            WriteExecutionPlan(options);
            return 0;
        }

        if (mode != "live-synthetic" ||
            !IsTrue(options, "--independent-authorization") ||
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
            MaxOutputTokens: BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            MaxRequestBytes: BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            MaxResponseBytes: 262_144,
            MaxRequestsPerProcess: BenchmarkScoring.ExtractionCaseCount *
                BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            MaxRetries: BenchmarkExecutionLimits.MaximumRetriesPerCase,
            RequestTimeoutSeconds: 20);
        var retrievalOptions = new OpenAiRetrievalItemGeneratorOptions(
            true,
            true,
            131_072,
            BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            262_144,
            BenchmarkScoring.RetrievalCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            BenchmarkExecutionLimits.MaximumRetriesPerCase,
            20);
        var evaluationOptions = new OpenAiAnswerEvaluatorOptions(
            true,
            true,
            131_072,
            BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt,
            BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt,
            262_144,
            BenchmarkScoring.EvaluationCaseCount * BenchmarkExecutionLimits.MaximumAttemptsPerCase,
            BenchmarkExecutionLimits.MaximumRetriesPerCase,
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
            (version == "v2" || workflow == "all");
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

    private static void WriteExecutionPlan(IReadOnlyDictionary<string, string> options)
    {
        Console.WriteLine(
            $"execution_plan benchmark_version={options.GetValueOrDefault("--benchmark-version", "v1")} " +
            $"workflow={options.GetValueOrDefault("--workflow", "all")} " +
            $"experiment={options.GetValueOrDefault("--experiment", "none")} " +
            $"maximum_retries_per_case={BenchmarkExecutionLimits.MaximumRetriesPerCase} " +
            $"maximum_attempts_per_case={BenchmarkExecutionLimits.MaximumAttemptsPerCase} " +
            $"request_timeout_seconds=20 " +
            $"maximum_input_bytes_per_attempt={BenchmarkExecutionLimits.MaximumInputBytesPerAttempt} " +
            $"maximum_request_bytes_per_attempt={BenchmarkExecutionLimits.MaximumRequestBytesPerAttempt} " +
            $"maximum_response_bytes_per_attempt={BenchmarkExecutionLimits.MaximumResponseBytesPerAttempt} " +
            $"maximum_output_tokens_per_attempt={BenchmarkExecutionLimits.MaximumOutputTokensPerAttempt} " +
            "status=not_started");
    }

    private static void WriteStop(string reason) =>
        Console.Error.WriteLine($"benchmark_stopped reason={reason}");
}
