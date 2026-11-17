using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.AiConsent;

namespace PersonalLearning.UnitTests;

public sealed class ProviderConsentServiceTests
{
    private static readonly DateTimeOffset GrantedAt =
        DateTimeOffset.Parse("2026-11-17T12:00:00Z");

    [Fact]
    public async Task ConsentMustBeExplicitCurrentVersionAndCanBeWithdrawnAndRenewed()
    {
        var repository = new FakeProviderConsentRepository();
        var service = CreateService("owner", repository);

        Assert.False((await service.GetAsync(CancellationToken.None)).IsGranted);
        await Assert.ThrowsAsync<ProviderConsentRequiredException>(() =>
            service.EnsureGrantedAsync(CancellationToken.None));
        await Assert.ThrowsAsync<InvalidProviderConsentException>(() =>
            service.GrantAsync(false, ProviderConsentService.CurrentDisclosureVersion, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidProviderConsentException>(() =>
            service.GrantAsync(true, "outdated", CancellationToken.None));

        await service.GrantAsync(
            true,
            ProviderConsentService.CurrentDisclosureVersion,
            CancellationToken.None);
        Assert.True((await service.GetAsync(CancellationToken.None)).IsGranted);
        await service.EnsureGrantedAsync(CancellationToken.None);

        await service.WithdrawAsync(CancellationToken.None);
        var withdrawn = await service.GetAsync(CancellationToken.None);
        Assert.False(withdrawn.IsGranted);
        Assert.Equal(GrantedAt, withdrawn.GrantedAt);
        Assert.Equal(GrantedAt, withdrawn.WithdrawnAt);
        await Assert.ThrowsAsync<ProviderConsentRequiredException>(() =>
            service.EnsureGrantedAsync(CancellationToken.None));

        await service.GrantAsync(
            true,
            ProviderConsentService.CurrentDisclosureVersion,
            CancellationToken.None);
        Assert.True((await service.GetAsync(CancellationToken.None)).IsGranted);
        Assert.Null(repository.Consent!.WithdrawnAt);
    }

    [Fact]
    public async Task ConsentRepositoryIsAlwaysAccessedUsingTheAuthenticatedOwner()
    {
        var repository = new FakeProviderConsentRepository();
        var ownerService = CreateService("owner", repository);
        var otherService = CreateService("other-user", repository);

        await ownerService.GrantAsync(
            true,
            ProviderConsentService.CurrentDisclosureVersion,
            CancellationToken.None);

        Assert.Equal("owner", repository.LastUserId);
        Assert.False((await otherService.GetAsync(CancellationToken.None)).IsGranted);
        Assert.Equal("other-user", repository.LastUserId);
        await otherService.WithdrawAsync(CancellationToken.None);
        Assert.True((await ownerService.GetAsync(CancellationToken.None)).IsGranted);
    }

    private static ProviderConsentService CreateService(
        string userId,
        FakeProviderConsentRepository repository) =>
        new(new FakeCurrentUser(userId), repository, new FixedTimeProvider(GrantedAt));

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject => subject;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeProviderConsentRepository : IProviderConsentRepository
    {
        public ProviderConsentRecord? Consent { get; private set; }

        public string? LastUserId { get; private set; }

        public Task<ProviderConsentRecord?> GetAsync(string userId, CancellationToken cancellationToken)
        {
            LastUserId = userId;
            return Task.FromResult(Consent?.UserId == userId ? Consent : null);
        }

        public Task GrantAsync(ProviderConsentRecord consent, CancellationToken cancellationToken)
        {
            LastUserId = consent.UserId;
            Consent = consent;
            return Task.CompletedTask;
        }

        public Task WithdrawAsync(
            string userId,
            DateTimeOffset withdrawnAt,
            CancellationToken cancellationToken)
        {
            LastUserId = userId;
            if (Consent?.UserId == userId)
            {
                Consent.Withdraw(withdrawnAt);
            }

            return Task.CompletedTask;
        }
    }
}
