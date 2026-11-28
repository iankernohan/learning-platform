using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PersonalLearning.Application.Ai;

namespace ProviderBenchmark;

public sealed record AnthropicBenchmarkProviderOptions(
    bool DataTransmissionApproved,
    bool ProviderControlsVerified,
    int MaxInputBytes,
    int MaxOutputTokens,
    int MaxRequestBytes,
    int MaxResponseBytes,
    int MaxRequestsPerProcess,
    int MaxRetries,
    int RequestTimeoutSeconds)
{
    public void Validate(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey) ||
            !DataTransmissionApproved ||
            !ProviderControlsVerified ||
            MaxInputBytes is < 1 or > 131_072 ||
            MaxOutputTokens is < 1 or > 8_192 ||
            MaxRequestBytes is < 1 or > 262_144 ||
            MaxResponseBytes is < 1 or > 262_144 ||
            MaxRequestsPerProcess is < 1 or > 10_000 ||
            MaxRetries is < 0 or > 2 ||
            RequestTimeoutSeconds is < 1 or > 60)
        {
            throw new InvalidOperationException(
                "Anthropic benchmark processing requires explicit approval, verified provider controls, a protected credential, and bounded limits.");
        }
    }
}

internal static class AnthropicBenchmarkTransport
{
    public const string ApiVersion = "2026-10-21";
    public static readonly Uri MessagesEndpoint = new("https://api.anthropic.com/v1/messages");
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);

    public static async Task<string> SendStructuredMessageAsync<TException>(
        HttpClient httpClient,
        string apiKey,
        string modelIdentifier,
        AnthropicBenchmarkProviderOptions options,
        string systemPrompt,
        string userContent,
        JsonElement adaptedSchema,
        Func<string, TException> createException,
        Func<int> incrementRequestsStarted,
        Action incrementAttemptCount,
        Action<string?, ProviderUsage?> recordMetadata,
        CancellationToken cancellationToken)
        where TException : Exception
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            model = modelIdentifier,
            max_tokens = options.MaxOutputTokens,
            system = systemPrompt,
            messages = new[]
            {
                new { role = "user", content = userContent }
            },
            output_config = new
            {
                format = new
                {
                    type = "json_schema",
                    schema = adaptedSchema
                }
            }
        });

        if (payload.Length > options.MaxRequestBytes)
        {
            throw createException("request_limit_exceeded");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.RequestTimeoutSeconds));

        try
        {
            for (var attempt = 0; ; attempt++)
            {
                if (incrementRequestsStarted() > options.MaxRequestsPerProcess)
                {
                    throw createException("request_budget_exhausted");
                }

                incrementAttemptCount();
                using var message = new HttpRequestMessage(HttpMethod.Post, MessagesEndpoint)
                {
                    Content = new ByteArrayContent(payload)
                };
                message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                message.Headers.TryAddWithoutValidation("anthropic-version", ApiVersion);

                HttpResponseMessage response;
                try
                {
                    response = await httpClient.SendAsync(
                        message,
                        HttpCompletionOption.ResponseHeadersRead,
                        deadline.Token);
                }
                catch (HttpRequestException) when (attempt < options.MaxRetries)
                {
                    await Task.Delay(RetryDelay, deadline.Token);
                    continue;
                }
                catch (HttpRequestException)
                {
                    throw createException("provider_unavailable");
                }

                using (response)
                {
                    if (IsTransient(response.StatusCode) && attempt < options.MaxRetries)
                    {
                        await Task.Delay(RetryDelay, deadline.Token);
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        throw createException("provider_request_failed");
                    }

                    var responseBytes = await ReadLimitedResponseAsync(
                        response,
                        options.MaxResponseBytes,
                        createException,
                        deadline.Token);
                    var (modelSnapshot, usage) = AnthropicResponseMetadataReader.Read(
                        responseBytes,
                        modelIdentifier);
                    recordMetadata(modelSnapshot, usage);
                    return ExtractStructuredJsonText(responseBytes, createException);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw createException("provider_timeout");
        }
        catch (HttpRequestException)
        {
            throw createException("provider_unavailable");
        }
        catch (IOException)
        {
            throw createException("provider_unavailable");
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;

    private static async Task<byte[]> ReadLimitedResponseAsync<TException>(
        HttpResponseMessage response,
        int maximumBytes,
        Func<string, TException> createException,
        CancellationToken cancellationToken)
        where TException : Exception
    {
        if (response.Content.Headers.ContentLength is > 0 and var contentLength &&
            contentLength > maximumBytes)
        {
            throw createException("response_limit_exceeded");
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
                throw createException("response_limit_exceeded");
            }

            buffer.Write(chunk, 0, read);
        }
    }

    private static string ExtractStructuredJsonText<TException>(
        byte[] responseBytes,
        Func<string, TException> createException)
        where TException : Exception
    {
        try
        {
            using var document = JsonDocument.Parse(responseBytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw createException("response_schema_invalid");
            }

            if (root.TryGetProperty("type", out var rootType) &&
                (rootType.ValueKind != JsonValueKind.String || rootType.GetString() != "message"))
            {
                throw createException("provider_incomplete");
            }

            if (!root.TryGetProperty("stop_reason", out var stopReason) ||
                stopReason.ValueKind != JsonValueKind.String)
            {
                throw createException("provider_incomplete");
            }

            var stopReasonValue = stopReason.GetString();
            if (stopReasonValue == "refusal")
            {
                throw createException("provider_refusal");
            }

            if (stopReasonValue != "end_turn")
            {
                throw createException("provider_incomplete");
            }

            if (!root.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Array)
            {
                throw createException("response_schema_invalid");
            }

            string? jsonText = null;
            foreach (var block in content.EnumerateArray())
            {
                if (!block.TryGetProperty("type", out var blockType) ||
                    blockType.ValueKind != JsonValueKind.String)
                {
                    throw createException("response_schema_invalid");
                }

                var blockTypeValue = blockType.GetString();
                if (blockTypeValue is "thinking" or "redacted_thinking")
                {
                    continue;
                }

                if (blockTypeValue == "text" &&
                    block.TryGetProperty("text", out var text) &&
                    text.ValueKind == JsonValueKind.String)
                {
                    if (jsonText is not null)
                    {
                        throw createException("response_schema_invalid");
                    }

                    jsonText = text.GetString();
                    continue;
                }

                throw createException("response_schema_invalid");
            }

            if (string.IsNullOrWhiteSpace(jsonText))
            {
                throw createException("response_schema_invalid");
            }

            return jsonText;
        }
        catch (JsonException)
        {
            throw createException("response_schema_invalid");
        }
        catch (InvalidOperationException)
        {
            throw createException("response_schema_invalid");
        }
    }
}
