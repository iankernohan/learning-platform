using System.Diagnostics.CodeAnalysis;

namespace PersonalLearning.Infrastructure.Ai;

internal static class AiModelIdentifier
{
    public const int MaxLength = 100;

    public static bool IsValid([NotNullWhen(true)] string? value) =>
        !string.IsNullOrEmpty(value) &&
        value.Length <= MaxLength &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');
}
