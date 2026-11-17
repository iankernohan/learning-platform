using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.AiConsent;

namespace PersonalLearning.Application.AiConsent;

public sealed class ProviderConsentService(
    ICurrentUser currentUser,
    IProviderConsentRepository repository,
    TimeProvider timeProvider) : IProviderConsentGate
{
    public const string CurrentDisclosureVersion = "1";

    public async Task<ProviderConsentStatus> GetAsync(CancellationToken cancellationToken)
    {
        var consent = await repository.GetAsync(currentUser.Subject, cancellationToken);
        var isGranted = consent is { IsGranted: true } &&
                        consent.DisclosureVersion == CurrentDisclosureVersion;
        return new ProviderConsentStatus(
            isGranted,
            CurrentDisclosureVersion,
            consent?.GrantedAt,
            consent?.WithdrawnAt);
    }

    public async Task GrantAsync(
        bool accepted,
        string disclosureVersion,
        CancellationToken cancellationToken)
    {
        if (!accepted || disclosureVersion != CurrentDisclosureVersion)
        {
            throw new InvalidProviderConsentException();
        }

        await repository.GrantAsync(
            new ProviderConsentRecord(
                currentUser.Subject,
                CurrentDisclosureVersion,
                timeProvider.GetUtcNow()),
            cancellationToken);
    }

    public Task WithdrawAsync(CancellationToken cancellationToken) =>
        repository.WithdrawAsync(
            currentUser.Subject,
            timeProvider.GetUtcNow(),
            cancellationToken);

    public async Task EnsureGrantedAsync(CancellationToken cancellationToken)
    {
        if (!(await GetAsync(cancellationToken)).IsGranted)
        {
            throw new ProviderConsentRequiredException();
        }
    }
}

public sealed record ProviderConsentStatus(
    bool IsGranted,
    string DisclosureVersion,
    DateTimeOffset? GrantedAt,
    DateTimeOffset? WithdrawnAt);

public sealed class InvalidProviderConsentException() : Exception(
    "Explicit acceptance of the current provider disclosure is required.");

public sealed class ProviderConsentRequiredException() : Exception(
    "Current provider consent is required before external AI processing.");
