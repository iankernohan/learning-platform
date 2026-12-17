using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Infrastructure.RetrievalItems;

namespace ProviderBenchmark;

public sealed class AnthropicRetrievalItemGenerator : IRetrievalItemGenerator, IProviderCallDiagnostics
{
    public const string Model = BenchmarkModels.ClaudeHaiku55;
    public const string PromptVersion = RetrievalGenerationWorkflowSpec.PromptVersion;

    public static readonly AnthropicAdaptedSchema AdaptedSchema =
        AnthropicBenchmarkSchemaAdapter.Adapt(RetrievalGenerationWorkflowSpec.CanonicalSchema);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly AnthropicBenchmarkProviderOptions _options;
    private int _requestsStarted;

    public int LastAttemptCount { get; private set; }

    public ProviderUsage? LastUsage { get; private set; }

    public string? LastModelSnapshot { get; private set; }

    public AnthropicRetrievalItemGenerator(
        HttpClient httpClient,
        string apiKey,
        AnthropicBenchmarkProviderOptions options)
    {
        options.Validate(apiKey);
        _httpClient = httpClient;
        _apiKey = apiKey;
        _options = options;
    }

    public async Task<RetrievalItemGenerationContract> GenerateAsync(
        RetrievalItemGenerationRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastAttemptCount = 0;
        LastUsage = null;
        LastModelSnapshot = null;

        var projection = RetrievalGenerationWorkflowSpec.CreateProjection(request);
        if (projection.ProjectionBytes.Length > _options.MaxInputBytes)
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.InputSizeLimitExceeded);
        }

        string jsonText;
        try
        {
            jsonText = await AnthropicBenchmarkTransport.SendStructuredMessageAsync(
                _httpClient,
                _apiKey,
                Model,
                _options,
                RetrievalGenerationWorkflowSpec.SystemPrompt,
                projection.ProjectionJson,
                AdaptedSchema.Schema,
                code => new RetrievalItemProviderException(code),
                () => Interlocked.Increment(ref _requestsStarted),
                () => LastAttemptCount++,
                (modelSnapshot, usage) =>
                {
                    LastModelSnapshot = modelSnapshot;
                    LastUsage = usage;
                },
                cancellationToken);
        }
        catch (RetrievalItemProviderException exception) when (exception.Code == "request_limit_exceeded")
        {
            throw new RetrievalItemGenerationValidationException(
                RetrievalItemGenerationValidationReason.RequestSizeLimitExceeded);
        }

        try
        {
            return RetrievalGenerationWorkflowSpec.ParseContract(
                jsonText,
                projection.ConceptIds,
                projection.ConnectionIds);
        }
        catch (JsonException)
        {
            throw new RetrievalItemProviderException("response_schema_invalid");
        }
        catch (InvalidOperationException)
        {
            throw new RetrievalItemProviderException("response_schema_invalid");
        }
    }
}
