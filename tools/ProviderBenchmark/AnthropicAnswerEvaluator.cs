using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace ProviderBenchmark;

public sealed class AnthropicAnswerEvaluator : IAnswerEvaluator, IProviderCallDiagnostics
{
    public const string Model = BenchmarkModels.ClaudeHaiku55;
    public const string PromptVersion = AnswerEvaluationWorkflowSpec.PromptVersion;

    public static readonly AnthropicAdaptedSchema AdaptedSchema =
        AnthropicBenchmarkSchemaAdapter.Adapt(AnswerEvaluationWorkflowSpec.CanonicalSchema);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly AnthropicBenchmarkProviderOptions _options;
    private int _requestsStarted;

    public int LastAttemptCount { get; private set; }

    public ProviderUsage? LastUsage { get; private set; }

    public string? LastModelSnapshot { get; private set; }

    public AnthropicAnswerEvaluator(
        HttpClient httpClient,
        string apiKey,
        AnthropicBenchmarkProviderOptions options)
    {
        options.Validate(apiKey);
        _httpClient = httpClient;
        _apiKey = apiKey;
        _options = options;
    }

    public Task<AnswerEvaluationResult> EvaluateAsync(
        AnswerEvaluationInput input,
        CancellationToken cancellationToken) =>
        EvaluateAsync(input, allowFollowUp: input.FollowUpAnswer is null, cancellationToken);

    public async Task<AnswerEvaluationResult> EvaluateAsync(
        AnswerEvaluationInput input,
        bool allowFollowUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastAttemptCount = 0;
        LastUsage = null;
        LastModelSnapshot = null;

        var projectedContext = AnswerEvaluationWorkflowSpec.ProjectInput(input, allowFollowUp);
        if (AnswerEvaluationWorkflowSpec.GetProjectedContextByteCount(projectedContext) > _options.MaxInputBytes)
        {
            throw new AnswerEvaluationProviderException("input_limit_exceeded");
        }

        var userContent = AnswerEvaluationWorkflowSpec.CreateUserContent(projectedContext);
        var jsonText = await AnthropicBenchmarkTransport.SendStructuredMessageAsync(
            _httpClient,
            _apiKey,
            Model,
            _options,
            AnswerEvaluationWorkflowSpec.SystemPrompt,
            userContent,
            AdaptedSchema.Schema,
            code => new AnswerEvaluationProviderException(code),
            () => Interlocked.Increment(ref _requestsStarted),
            () => LastAttemptCount++,
            (modelSnapshot, usage) =>
            {
                LastModelSnapshot = modelSnapshot;
                LastUsage = usage;
            },
            cancellationToken);

        try
        {
            return AnswerEvaluationWorkflowSpec.DeserializeResult(jsonText);
        }
        catch (JsonException)
        {
            throw new AnswerEvaluationProviderException("response_schema_invalid");
        }
        catch (InvalidOperationException)
        {
            throw new AnswerEvaluationProviderException("response_schema_invalid");
        }
    }
}
