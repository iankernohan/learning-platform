using PersonalLearning.Infrastructure.Knowledge;

namespace ProviderBenchmark;

public static class BenchmarkProviders
{
    public const string OpenAi = "openai";
    public const string Anthropic = "anthropic";
}

public static class BenchmarkModels
{
    public const string Gpt6Luna = OpenAiKnowledgeProcessor.Model;
    public const string ClaudeHaiku55 = "claude-haiku-5-5";
}

public sealed record BenchmarkProviderSelection(
    string ProviderIdentifier,
    string ModelIdentifier,
    string SchemaEnvelopeMode)
{
    public static readonly BenchmarkProviderSelection Default = new(
        BenchmarkProviders.OpenAi,
        BenchmarkModels.Gpt6Luna,
        "canonical-strict");

    public static readonly BenchmarkProviderSelection AnthropicHaiku55 = new(
        BenchmarkProviders.Anthropic,
        BenchmarkModels.ClaudeHaiku55,
        AnthropicBenchmarkSchemaAdapter.EnvelopeMode);

    public static bool TryResolve(
        string? provider,
        string? model,
        out BenchmarkProviderSelection selection,
        out string error)
    {
        var resolvedProvider = provider ?? BenchmarkProviders.OpenAi;
        switch (resolvedProvider)
        {
            case BenchmarkProviders.OpenAi:
                if (model is null or BenchmarkModels.Gpt6Luna)
                {
                    selection = Default;
                    error = string.Empty;
                    return true;
                }

                selection = Default;
                error = $"Invalid model '{model}' for provider '{BenchmarkProviders.OpenAi}'. Supported model: '{BenchmarkModels.Gpt6Luna}'.";
                return false;

            case BenchmarkProviders.Anthropic:
                if (model is null or BenchmarkModels.ClaudeHaiku55)
                {
                    selection = AnthropicHaiku55;
                    error = string.Empty;
                    return true;
                }

                selection = Default;
                error = $"Invalid model '{model}' for provider '{BenchmarkProviders.Anthropic}'. Supported model: '{BenchmarkModels.ClaudeHaiku55}'.";
                return false;

            default:
                selection = Default;
                error = $"Invalid provider '{resolvedProvider}'. Supported providers: '{BenchmarkProviders.OpenAi}', '{BenchmarkProviders.Anthropic}'.";
                return false;
        }
    }

    public static bool IsSafeModelIdentifier(string? value) =>
        IsSafeModelIdentifier(value, BenchmarkModels.Gpt6Luna) ||
        IsSafeModelIdentifier(value, BenchmarkModels.ClaudeHaiku55);

    public static bool IsSafeModelIdentifier(string? value, string expectedModelIdentifier) =>
        !string.IsNullOrEmpty(value) &&
        value.Length <= 100 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') &&
        (string.Equals(value, expectedModelIdentifier, StringComparison.Ordinal) ||
         value.StartsWith(expectedModelIdentifier + "-", StringComparison.Ordinal));
}
