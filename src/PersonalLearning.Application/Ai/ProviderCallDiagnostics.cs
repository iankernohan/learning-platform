namespace PersonalLearning.Application.Ai;

public sealed record ProviderUsage(int? InputTokens, int? OutputTokens, decimal? CostUsd);

public interface IProviderCallDiagnostics
{
    int LastAttemptCount { get; }

    ProviderUsage? LastUsage { get; }

    string? LastModelSnapshot { get; }
}
