using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PersonalLearning.Application.Ai;
using PersonalLearning.Application.ImageTextExtraction;
using PersonalLearning.Infrastructure.Ai;

namespace PersonalLearning.Infrastructure.ImageTextExtraction;

public sealed record OpenAiImageTextExtractorOptions(
    bool DataTransmissionApproved,
    bool ProviderControlsVerified,
    int MaxInputBytes,
    int MaxOutputTokens,
    int MaxRequestBytes,
    int MaxResponseBytes,
    int MaxRequestsPerProcess,
    int MaxRetries,
    int RequestTimeoutSeconds,
    string Model = OpenAiImageTextExtractor.Model,
    string DefaultReasoningEffort = OpenAiImageTextExtractor.DefaultReasoningEffortValue,
    string HighAccuracyReasoningEffort = OpenAiImageTextExtractor.DefaultHighAccuracyReasoningEffortValue,
    string ImageDetail = OpenAiImageTextExtractor.DefaultImageDetailValue)
{
    public const int MaxSupportedInputBytes = 8_388_608;
    public const int MaxSupportedOutputTokens = 16_384;
    public const int MaxSupportedRequestBytes = 12_582_912;
    public const int MaxSupportedResponseBytes = 524_288;
    public const int MaxSupportedRequestsPerProcess = 10_000;
    public const int MaxSupportedRetries = 2;
    public const int MaxSupportedTimeoutSeconds = 120;

    private static readonly HashSet<string> AllowedReasoningEfforts = new(StringComparer.Ordinal)
    {
        "none",
        "minimal",
        "low",
        "medium",
        "high"
    };

    private static readonly HashSet<string> AllowedImageDetails = new(StringComparer.Ordinal)
    {
        "auto",
        "low",
        "high"
    };

    public void Validate(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey) ||
            !DataTransmissionApproved ||
            !ProviderControlsVerified ||
            !AiModelIdentifier.IsValid(Model) ||
            MaxInputBytes is < 1 or > MaxSupportedInputBytes ||
            MaxOutputTokens is < 1 or > MaxSupportedOutputTokens ||
            MaxRequestBytes is < 1 or > MaxSupportedRequestBytes ||
            MaxResponseBytes is < 1 or > MaxSupportedResponseBytes ||
            MaxRequestsPerProcess is < 1 or > MaxSupportedRequestsPerProcess ||
            MaxRetries is < 0 or > MaxSupportedRetries ||
            RequestTimeoutSeconds is < 1 or > MaxSupportedTimeoutSeconds ||
            string.IsNullOrEmpty(DefaultReasoningEffort) ||
            !AllowedReasoningEfforts.Contains(DefaultReasoningEffort) ||
            string.IsNullOrEmpty(HighAccuracyReasoningEffort) ||
            !AllowedReasoningEfforts.Contains(HighAccuracyReasoningEffort) ||
            string.IsNullOrEmpty(ImageDetail) ||
            !AllowedImageDetails.Contains(ImageDetail))
        {
            throw new InvalidOperationException(
                "OpenAI image text extraction requires explicit approval, verified provider controls, a server-side key, a valid model identifier, valid reasoning/detail settings, and bounded limits.");
        }
    }
}

public sealed class OpenAiImageTextExtractor : IImageTextExtractor, IProviderCallDiagnostics
{
    public const string Model = "gpt-6-luna";
    public const string PromptVersion = ImageTextExtractionWorkflowSpec.PromptVersion;
    public const string DefaultReasoningEffortValue = "none";
    public const string DefaultHighAccuracyReasoningEffortValue = "low";
    public const string DefaultImageDetailValue = "high";

    private static readonly Uri ResponsesEndpoint = new("https://api.openai.com/v1/responses");
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly OpenAiImageTextExtractorOptions _options;
    private int _requestsStarted;

    public string ConfiguredModel => _options.Model;

    public string DefaultReasoningEffort => _options.DefaultReasoningEffort;

    public string HighAccuracyReasoningEffort => _options.HighAccuracyReasoningEffort;

    public string ImageDetail => _options.ImageDetail;

    public int LastAttemptCount { get; private set; }

    public ProviderUsage? LastUsage { get; private set; }

    public string? LastModelSnapshot { get; private set; }

    public OpenAiImageTextExtractor(
        HttpClient httpClient,
        string apiKey,
        OpenAiImageTextExtractorOptions options)
    {
        options.Validate(apiKey);
        _httpClient = httpClient;
        _apiKey = apiKey;
        _options = options;
    }

    public async Task<ImageTextExtractionResult> ExtractAsync(
        ImageTextExtractionRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastAttemptCount = 0;
        LastUsage = null;
        LastModelSnapshot = null;

        if (request.ImageBytes.IsEmpty)
        {
            throw new ImageTextExtractionProviderException("input_empty");
        }

        if (request.ImageBytes.Length > _options.MaxInputBytes)
        {
            throw new ImageTextExtractionProviderException("input_limit_exceeded");
        }

        if (string.IsNullOrEmpty(request.MimeType) ||
            !ImageTextExtractionOptions.AllowedMimeTypes.Contains(request.MimeType, StringComparer.Ordinal))
        {
            throw new ImageTextExtractionProviderException("unsupported_media_type");
        }

        var userText = ImageTextExtractionWorkflowSpec.CreateUserText(request);
        var imageDataUrl = $"data:{request.MimeType};base64,{Convert.ToBase64String(request.ImageBytes.Span)}";
        var reasoningEffort = request.HighAccuracy
            ? _options.HighAccuracyReasoningEffort
            : _options.DefaultReasoningEffort;

        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            model = ConfiguredModel,
            store = false,
            reasoning = new
            {
                effort = reasoningEffort
            },
            max_output_tokens = _options.MaxOutputTokens,
            input = new object[]
            {
                new
                {
                    role = "system",
                    content = ImageTextExtractionWorkflowSpec.SystemPrompt
                },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "input_text",
                            text = userText
                        },
                        new
                        {
                            type = "input_image",
                            image_url = imageDataUrl,
                            detail = _options.ImageDetail
                        }
                    }
                }
            },
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = ImageTextExtractionWorkflowSpec.SchemaName,
                    strict = true,
                    schema = ImageTextExtractionWorkflowSpec.CanonicalSchema
                }
            }
        });

        if (payload.Length > _options.MaxRequestBytes)
        {
            throw new ImageTextExtractionProviderException("request_limit_exceeded");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));

        try
        {
            for (var attempt = 0; ; attempt++)
            {
                if (Interlocked.Increment(ref _requestsStarted) > _options.MaxRequestsPerProcess)
                {
                    throw new ImageTextExtractionProviderException("request_budget_exhausted");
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
                    throw new ImageTextExtractionProviderException("provider_unavailable");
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
                        throw new ImageTextExtractionProviderException("provider_request_failed");
                    }

                    var responseBytes = await ReadLimitedResponseAsync(
                        response,
                        _options.MaxResponseBytes,
                        deadline.Token);
                    (LastModelSnapshot, LastUsage) = OpenAiResponseMetadataReader.Read(responseBytes, ConfiguredModel);
                    return ParseExtraction(responseBytes, LastModelSnapshot ?? ConfiguredModel);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new ImageTextExtractionProviderException("provider_timeout");
        }
        catch (IOException)
        {
            throw new ImageTextExtractionProviderException("provider_unavailable");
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
            throw new ImageTextExtractionProviderException("response_limit_exceeded");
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
                throw new ImageTextExtractionProviderException("response_limit_exceeded");
            }

            buffer.Write(chunk, 0, read);
        }
    }

    private static ImageTextExtractionResult ParseExtraction(byte[] responseBytes, string modelUsed)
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
                throw new ImageTextExtractionProviderException("provider_incomplete");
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
                        throw new ImageTextExtractionProviderException("provider_refusal");
                    }

                    if (type.GetString() == "output_text" &&
                        part.TryGetProperty("text", out var text) &&
                        text.ValueKind == JsonValueKind.String)
                    {
                        if (extractionJson is not null)
                        {
                            throw new ImageTextExtractionProviderException("response_schema_invalid");
                        }

                        extractionJson = text.GetString();
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(extractionJson))
            {
                throw new ImageTextExtractionProviderException("response_schema_invalid");
            }

            return ImageTextExtractionWorkflowSpec.DeserializeResponse(extractionJson, modelUsed);
        }
        catch (JsonException)
        {
            throw new ImageTextExtractionProviderException("response_schema_invalid");
        }
        catch (InvalidOperationException)
        {
            throw new ImageTextExtractionProviderException("response_schema_invalid");
        }
    }
}
