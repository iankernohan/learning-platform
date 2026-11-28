using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Infrastructure.Knowledge;

namespace ProviderBenchmark;

public sealed class AnthropicKnowledgeProcessor : IKnowledgeProcessor, IProviderCallDiagnostics
{
    public const string Model = BenchmarkModels.ClaudeHaiku55;
    public const string PromptVersion = KnowledgeExtractionWorkflowSpec.PromptVersion;

    public static readonly AnthropicAdaptedSchema AdaptedSchema =
        AnthropicBenchmarkSchemaAdapter.Adapt(KnowledgeExtractionWorkflowSpec.CanonicalSchema);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly AnthropicBenchmarkProviderOptions _options;
    private int _requestsStarted;

    public int LastAttemptCount { get; private set; }

    public ProviderUsage? LastUsage { get; private set; }

    public string? LastModelSnapshot { get; private set; }

    public AnthropicKnowledgeProcessor(
        HttpClient httpClient,
        string apiKey,
        AnthropicBenchmarkProviderOptions options)
    {
        options.Validate(apiKey);
        _httpClient = httpClient;
        _apiKey = apiKey;
        _options = options;
    }

    public async Task<KnowledgeExtractionContract> ExtractAsync(
        KnowledgeExtractionRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastAttemptCount = 0;
        LastUsage = null;
        LastModelSnapshot = null;

        if (KnowledgeExtractionWorkflowSpec.GetInputByteCount(request) > _options.MaxInputBytes)
        {
            throw new KnowledgeProviderException("input_limit_exceeded");
        }

        var userContent = KnowledgeExtractionWorkflowSpec.CreateUserContent(request);
        var jsonText = await AnthropicBenchmarkTransport.SendStructuredMessageAsync(
            _httpClient,
            _apiKey,
            Model,
            _options,
            KnowledgeExtractionWorkflowSpec.SystemPrompt,
            userContent,
            AdaptedSchema.Schema,
            code => new KnowledgeProviderException(code),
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
            return KnowledgeExtractionWorkflowSpec.DeserializeContract(jsonText);
        }
        catch (JsonException)
        {
            throw new KnowledgeProviderException("response_schema_invalid");
        }
        catch (InvalidOperationException)
        {
            throw new KnowledgeProviderException("response_schema_invalid");
        }
    }
}
