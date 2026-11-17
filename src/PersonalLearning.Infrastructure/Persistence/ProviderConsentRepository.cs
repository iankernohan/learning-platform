using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Domain.AiConsent;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ProviderConsentRepository(LearningDbContext dbContext) : IProviderConsentRepository
{
    public Task<ProviderConsentRecord?> GetAsync(string userId, CancellationToken cancellationToken) =>
        dbContext.ProviderConsents
            .AsNoTracking()
            .SingleOrDefaultAsync(consent => consent.UserId == userId, cancellationToken);

    public async Task GrantAsync(ProviderConsentRecord consent, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO provider_consents
                ("UserId", "DisclosureVersion", "GrantedAt", "WithdrawnAt")
            VALUES
                ({consent.UserId}, {consent.DisclosureVersion}, {consent.GrantedAt}, NULL)
            ON CONFLICT ("UserId") DO UPDATE SET
                "DisclosureVersion" = EXCLUDED."DisclosureVersion",
                "GrantedAt" = EXCLUDED."GrantedAt",
                "WithdrawnAt" = NULL
            """,
            cancellationToken);
    }

    public async Task WithdrawAsync(
        string userId,
        DateTimeOffset withdrawnAt,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE provider_consents
            SET "WithdrawnAt" = {withdrawnAt}
            WHERE "UserId" = {userId}
            """,
            cancellationToken);
    }
}
