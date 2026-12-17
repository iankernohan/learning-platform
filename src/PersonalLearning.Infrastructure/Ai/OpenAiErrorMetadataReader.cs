using System.Text.Json;

namespace PersonalLearning.Infrastructure.Ai;

internal readonly record struct OpenAiErrorMetadata(
    string? Type,
    string? Code,
    string? Param);

internal static class OpenAiErrorMetadataReader
{
    public const int MaxErrorBodyBytes = 16_384;
    public const int MaxIdentifierLength = 100;

    public static async Task<OpenAiErrorMetadata> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.Content is null)
        {
            return default;
        }

        if (response.Content.Headers.ContentLength is > MaxErrorBodyBytes)
        {
            return default;
        }

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[4_096];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > MaxErrorBodyBytes)
                {
                    return default;
                }

                buffer.Write(chunk, 0, read);
            }

            return Read(buffer.ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or OperationCanceledException)
        {
            return default;
        }
    }

    public static OpenAiErrorMetadata Read(byte[] responseBytes)
    {
        if (responseBytes.Length == 0)
        {
            return default;
        }

        try
        {
            using var document = JsonDocument.Parse(responseBytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("error", out var error) ||
                error.ValueKind != JsonValueKind.Object)
            {
                return default;
            }

            return new OpenAiErrorMetadata(
                ReadIdentifier(error, "type"),
                ReadIdentifier(error, "code"),
                ReadIdentifier(error, "param"));
        }
        catch (JsonException)
        {
            return default;
        }
    }

    public static OpenAiErrorMetadata ReadIncompleteMetadata(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return default;
        }

        var status = ReadIdentifier(root, "status");
        string? reasonOrCode = null;
        string? param = null;

        if (root.TryGetProperty("incomplete_details", out var details) &&
            details.ValueKind == JsonValueKind.Object)
        {
            reasonOrCode = ReadIdentifier(details, "reason");
        }

        if (root.TryGetProperty("error", out var error) &&
            error.ValueKind == JsonValueKind.Object)
        {
            reasonOrCode ??= ReadIdentifier(error, "code");
            param = ReadIdentifier(error, "param");
        }

        return new OpenAiErrorMetadata(status, reasonOrCode, param);
    }

    public static string? SanitizeIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxIdentifierLength)
        {
            return null;
        }

        var first = value[0];
        if (!char.IsAsciiLetterOrDigit(first))
        {
            return null;
        }

        foreach (var ch in value)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('_' or '-' or '.'))
            {
                return null;
            }
        }

        return value;
    }

    private static string? ReadIdentifier(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? SanitizeIdentifier(property.GetString())
            : null;
}
