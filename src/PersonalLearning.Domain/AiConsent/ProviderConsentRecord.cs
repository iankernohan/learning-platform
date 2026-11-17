namespace PersonalLearning.Domain.AiConsent;

public sealed class ProviderConsentRecord
{
    private ProviderConsentRecord()
    {
        UserId = string.Empty;
        DisclosureVersion = string.Empty;
    }

    public ProviderConsentRecord(string userId, string disclosureVersion, DateTimeOffset grantedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(disclosureVersion);
        UserId = userId;
        DisclosureVersion = disclosureVersion;
        GrantedAt = grantedAt;
    }

    public string UserId { get; private set; }

    public string DisclosureVersion { get; private set; }

    public DateTimeOffset GrantedAt { get; private set; }

    public DateTimeOffset? WithdrawnAt { get; private set; }

    public bool IsGranted => WithdrawnAt is null;

    public void Withdraw(DateTimeOffset withdrawnAt)
    {
        WithdrawnAt = withdrawnAt;
    }
}
