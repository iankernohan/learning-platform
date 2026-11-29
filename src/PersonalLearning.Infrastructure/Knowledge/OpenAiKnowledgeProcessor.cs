using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Infrastructure.Ai;

namespace PersonalLearning.Infrastructure.Knowledge;

public sealed record OpenAiKnowledgeProcessorOptions(
    bool DataTransmissionApproved,
    bool ProviderControlsVerified,
    int MaxInputBytes,
    int MaxOutputTokens,
    int MaxRequestBytes,
    int MaxResponseBytes,
    int MaxRequestsPerProcess,
    int MaxRetries,
    int RequestTimeoutSeconds,
    string Model = OpenAiKnowledgeProcessor.Model)
{
    public void Validate(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey) ||
            !DataTransmissionApproved ||
            !ProviderControlsVerified ||
            !AiModelIdentifier.IsValid(Model) ||
            MaxInputBytes is < 1 or > 131_072 ||
            MaxOutputTokens is < 1 or > 8_192 ||
            MaxRequestBytes is < 1 or > 262_144 ||
            MaxResponseBytes is < 1 or > 262_144 ||
            MaxRequestsPerProcess is < 1 or > 10_000 ||
            MaxRetries is < 0 or > 2 ||
            RequestTimeoutSeconds is < 1 or > 60)
        {
            throw new InvalidOperationException(
                "OpenAI knowledge processing requires explicit approval, verified provider controls, a server-side key, a valid model identifier, and bounded limits.");
        }
    }
}

public sealed class OpenAiKnowledgeProcessor : IKnowledgeProcessor, IProviderCallDiagnostics
{
    public const string Model = "gpt-6-luna";
    public const string PromptVersion = KnowledgeExtractionWorkflowSpec.PromptVersion;

    private static readonly Uri ResponsesEndpoint = new("https://api.openai.com/v1/responses");
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly OpenAiKnowledgeProcessorOptions _options;
    private int _requestsStarted;

    public string ConfiguredModel => _options.Model;

    public int LastAttemptCount { get; private set; }

    public ProviderUsage? LastUsage { get; private set; }

    public string? LastModelSnapshot { get; private set; }

    public OpenAiKnowledgeProcessor(
        HttpClient httpClient,
        string apiKey,
        OpenAiKnowledgeProcessorOptions options)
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

        var sourceBytes = KnowledgeExtractionWorkflowSpec.GetInputByteCount(request);
        if (sourceBytes > _options.MaxInputBytes)
        {
            throw new KnowledgeProviderException("input_limit_exceeded");
        }

        var userContent = KnowledgeExtractionWorkflowSpec.CreateUserContent(request);
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            model = ConfiguredModel,
            store = false,
            max_output_tokens = _options.MaxOutputTokens,
            input = new object[]
            {
                new
                {
                    role = "system",
                    content = KnowledgeExtractionWorkflowSpec.SystemPrompt
                },
                new { role = "user", content = userContent }
            },
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = KnowledgeExtractionWorkflowSpec.SchemaName,
                    strict = true,
                    schema = KnowledgeExtractionWorkflowSpec.CanonicalSchema
                }
            }
        });

        if (payload.Length > _options.MaxRequestBytes)
        {
            throw new KnowledgeProviderException("request_limit_exceeded");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));

        try
        {
            for (var attempt = 0; ; attempt++)
            {
                if (Interlocked.Increment(ref _requestsStarted) > _options.MaxRequestsPerProcess)
                {
                    throw new KnowledgeProviderException("request_budget_exhausted");
                }

                LastAttemptCount++;
                using var message = new HttpRequestMessage(HttpMethod.Post, ResponsesEndpoint)
                {
                    Content = new ByteArrayContent(payload)
                };
                message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

                HttpResponseMessage response;
                try
                {
                    response = await _httpClient.SendAsync(
                        message,
                        HttpCompletionOption.ResponseHeadersRead,
                        deadline.Token);
                }
                catch (HttpRequestException) when (attempt < _options.MaxRetries)
                {
                    await Task.Delay(RetryDelay, deadline.Token);
                    continue;
                }
                catch (HttpRequestException)
                {
                    throw new KnowledgeProviderException("provider_unavailable");
                }

                using (response)
                {
                    if (IsTransient(response.StatusCode) && attempt < _options.MaxRetries)
                    {
                        await Task.Delay(RetryDelay, deadline.Token);
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        throw new KnowledgeProviderException("provider_request_failed");
                    }

                    var responseBytes = await ReadLimitedResponseAsync(
                        response,
                        _options.MaxResponseBytes,
                        deadline.Token);
                    (LastModelSnapshot, LastUsage) = OpenAiResponseMetadataReader.Read(responseBytes, ConfiguredModel);
                    return ParseExtraction(responseBytes);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new KnowledgeProviderException("provider_timeout");
        }
        catch (IOException)
        {
            throw new KnowledgeProviderException("provider_unavailable");
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;

    private static async Task<byte[]> ReadLimitedResponseAsync(
        HttpResponseMessage response,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is > 0 and var contentLength &&
            contentLength > maximumBytes)
        {
            throw new KnowledgeProviderException("response_limit_exceeded");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8_192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > maximumBytes)
            {
                throw new KnowledgeProviderException("response_limit_exceeded");
            }

            buffer.Write(chunk, 0, read);
        }
    }

    private static KnowledgeExtractionContract ParseExtraction(byte[] responseBytes)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBytes);
            var root = document.RootElement;
            if (!root.TryGetProperty("status", out var status) ||
                status.ValueKind != JsonValueKind.String ||
                status.GetString() != "completed" ||
                !root.TryGetProperty("output", out var output) ||
                output.ValueKind != JsonValueKind.Array)
            {
                throw new KnowledgeProviderException("provider_incomplete");
            }

            string? extractionJson = null;
            foreach (var item in output.EnumerateArray())
            {
                if (!item.TryGetProperty("content", out var content) ||
                    content.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var part in content.EnumerateArray())
                {
                    if (!part.TryGetProperty("type", out var type) ||
                        type.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    if (type.GetString() == "refusal")
                    {
                        throw new KnowledgeProviderException("provider_refusal");
                    }

                    if (type.GetString() == "output_text" &&
                        part.TryGetProperty("text", out var text) &&
                        text.ValueKind == JsonValueKind.String)
                    {
                        if (extractionJson is not null)
                        {
                            throw new KnowledgeProviderException("response_schema_invalid");
                        }

                        extractionJson = text.GetString();
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(extractionJson))
            {
                throw new KnowledgeProviderException("response_schema_invalid");
            }

            return KnowledgeExtractionWorkflowSpec.DeserializeContract(extractionJson);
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

public sealed class KnowledgeProviderException(string code)
    : Exception("The configured knowledge provider request failed.")
{
    public string Code { get; } = code;
}
