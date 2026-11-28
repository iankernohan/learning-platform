using System.Text.Json;
using PersonalLearning.Application.Ai;

namespace ProviderBenchmark;

internal static class AnthropicResponseMetadataReader
{
    public static (string? ModelSnapshot, ProviderUsage? Usage) Read(
        byte[] responseBytes,
        string expectedModelIdentifier)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }

            var model = root.TryGetProperty("model", out var modelProperty) &&
                modelProperty.ValueKind == JsonValueKind.String &&
                BenchmarkProviderSelection.IsSafeModelIdentifier(modelProperty.GetString(), expectedModelIdentifier)
                    ? modelProperty.GetString()
                    : null;
            var usage = root.TryGetProperty("usage", out var usageProperty) &&
                usageProperty.ValueKind == JsonValueKind.Object
                    ? ReadUsage(usageProperty)
                    : null;
            return (model, usage);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static ProviderUsage? ReadUsage(JsonElement usage)
    {
        var inputTokens = ReadTotalInputTokens(usage);
        var outputTokens = ReadTokenCount(usage, "output_tokens");
        return inputTokens is null && outputTokens is null
            ? null
            : new ProviderUsage(inputTokens, outputTokens, null);
    }

    private static int? ReadTotalInputTokens(JsonElement usage)
    {
        var baseInput = ReadTokenCount(usage, "input_tokens");
        if (baseInput is null)
        {
            return null;
        }

        var cacheCreation = ReadOptionalTokenCount(usage, "cache_creation_input_tokens");
        var cacheRead = ReadOptionalTokenCount(usage, "cache_read_input_tokens");
        if (cacheCreation is null || cacheRead is null)
        {
            return null;
        }

        var total = (long)baseInput.Value + cacheCreation.Value + cacheRead.Value;
        return total is >= 0 and <= 10_000_000 ? (int)total : null;
    }

    private static int? ReadOptionalTokenCount(JsonElement usage, string name)
    {
        if (!usage.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return 0;
        }

        return ReadTokenCount(usage, name);
    }

    private static int? ReadTokenCount(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var count) &&
        count is >= 0 and <= 10_000_000
            ? count
            : null;
}
