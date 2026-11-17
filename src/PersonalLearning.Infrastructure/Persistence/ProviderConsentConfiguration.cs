using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.AiConsent;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ProviderConsentConfiguration : IEntityTypeConfiguration<ProviderConsentRecord>
{
    public void Configure(EntityTypeBuilder<ProviderConsentRecord> builder)
    {
        builder.ToTable("provider_consents");
        builder.HasKey(consent => consent.UserId);
        builder.Property(consent => consent.UserId).IsRequired();
        builder.Property(consent => consent.DisclosureVersion).IsRequired();
        builder.Property(consent => consent.GrantedAt).IsRequired();
        builder.Property(consent => consent.WithdrawnAt);
    }
}
