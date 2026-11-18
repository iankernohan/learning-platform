using System.Text.Json;
using PersonalLearning.Application.Ai;

namespace PersonalLearning.Infrastructure.Ai;

internal static class OpenAiResponseMetadataReader
{
    public static (string? ModelSnapshot, ProviderUsage? Usage) Read(
        byte[] responseBytes,
        string expectedModelIdentifier)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBytes);
            var root = document.RootElement;
            var model = root.TryGetProperty("model", out var modelProperty) &&
                modelProperty.ValueKind == JsonValueKind.String &&
                IsSafeModelIdentifier(modelProperty.GetString(), expectedModelIdentifier)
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
        var inputTokens = ReadTokenCount(usage, "input_tokens");
        var outputTokens = ReadTokenCount(usage, "output_tokens");
        decimal? costUsd = null;
        if (usage.TryGetProperty("cost_usd", out var cost) &&
            cost.ValueKind == JsonValueKind.Number &&
            cost.TryGetDecimal(out var parsedCost) &&
            parsedCost is >= 0 and <= 1_000)
        {
            costUsd = parsedCost;
        }

        return inputTokens is null && outputTokens is null && costUsd is null
            ? null
            : new ProviderUsage(inputTokens, outputTokens, costUsd);
    }

    private static int? ReadTokenCount(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var count) &&
        count is >= 0 and <= 10_000_000
            ? count
            : null;

    private static bool IsSafeModelIdentifier(string? value, string expectedModelIdentifier) =>
        !string.IsNullOrEmpty(value) &&
        value.Length <= 100 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') &&
        (string.Equals(value, expectedModelIdentifier, StringComparison.Ordinal) ||
         value.StartsWith(expectedModelIdentifier + "-", StringComparison.Ordinal));
}
