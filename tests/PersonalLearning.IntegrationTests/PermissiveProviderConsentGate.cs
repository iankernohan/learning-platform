using PersonalLearning.Application.AiConsent;

namespace PersonalLearning.IntegrationTests;

internal sealed class PermissiveProviderConsentGate : IProviderConsentGate
{
    public Task EnsureGrantedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
