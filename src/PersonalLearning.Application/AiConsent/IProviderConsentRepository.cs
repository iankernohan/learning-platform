using PersonalLearning.Domain.AiConsent;

namespace PersonalLearning.Application.AiConsent;

public interface IProviderConsentRepository
{
    Task<ProviderConsentRecord?> GetAsync(string userId, CancellationToken cancellationToken);

    Task GrantAsync(ProviderConsentRecord consent, CancellationToken cancellationToken);

    Task WithdrawAsync(string userId, DateTimeOffset withdrawnAt, CancellationToken cancellationToken);
}

public interface IProviderConsentGate
{
    Task EnsureGrantedAsync(CancellationToken cancellationToken);
}
