using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace ProviderBenchmark;

public static class ProviderBenchmarkCommand
{
    private static readonly string[] KnownOptions =
    [
        "--mode",
        "--provider",
        "--model",
        "--benchmark-version",
        "--experiment",
        "--workflow",
        "--source-revision",
        "--independent-authorization",
        "--disclosure-verified",
        "--data-transmission-approved",
        "--provider-controls-verified",
        "--confirm-synthetic-only"
    ];

    public static Task<int> RunAsync(string[] args) =>
        RunAsync(args, Console.Out, Console.Error, Environment.GetEnvironmentVariable);

    internal static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<string, string?> getEnvironmentVariable)
    {
        if (!TryParse(args, out var options, out var providerSelection, out var parseError))
        {
            WriteStop(error, parseError);
            return 2;
        }

        var mode = options["--mode"];
        if (mode == "preflight")
        {
            WriteExecutionPlan(output, options, providerSelection);
            return 0;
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
            sourceRevision);
        using var knowledgeClient = telemetryCollector.CreateHttpClient("extraction", new HttpClientHandler());
        using var retrievalClient = telemetryCollector.CreateHttpClient("retrieval", new HttpClientHandler());
        using var evaluationClient = telemetryCollector.CreateHttpClient("evaluation", new HttpClientHandler());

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

    private static bool TryParse(
        string[] args,
        out Dictionary<string, string> options,
        out BenchmarkProviderSelection providerSelection,
        out string error)
    {
        options = new Dictionary<string, string>(StringComparer.Ordinal);
        providerSelection = BenchmarkProviderSelection.Default;
        error = "Invalid arguments. Use --mode preflight or --mode live-synthetic with supported options.";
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

    private static void WriteExecutionPlan(
        TextWriter output,
        IReadOnlyDictionary<string, string> options,
        BenchmarkProviderSelection providerSelection)
    {
        output.WriteLine(
            $"execution_plan provider={providerSelection.ProviderIdentifier} " +
            $"model={providerSelection.ModelIdentifier} " +
            $"schema_envelope={providerSelection.SchemaEnvelopeMode} " +
            $"benchmark_version={options.GetValueOrDefault("--benchmark-version", "v1")} " +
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

    private static void WriteStop(TextWriter error, string reason) =>
        error.WriteLine($"benchmark_stopped reason={reason}");
}
