using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscriptionRecord>
{
    public void Configure(EntityTypeBuilder<PushSubscriptionRecord> builder)
    {
        builder.ToTable("push_subscriptions");
        builder.HasKey(subscription => subscription.Id);
        builder.Property(subscription => subscription.Id).ValueGeneratedNever();
        builder.Property(subscription => subscription.UserId).IsRequired();
        builder.Property(subscription => subscription.Endpoint)
            .IsRequired()
            .HasMaxLength(PushSubscriptionRecord.MaxEndpointLength);
        builder.Property(subscription => subscription.P256dh)
            .IsRequired()
            .HasMaxLength(PushSubscriptionRecord.MaxP256dhLength);
        builder.Property(subscription => subscription.Auth)
            .IsRequired()
            .HasMaxLength(PushSubscriptionRecord.MaxAuthLength);
        builder.Property(subscription => subscription.DeviceLabel)
            .HasMaxLength(PushSubscriptionRecord.MaxDeviceLabelLength);
        builder.Property(subscription => subscription.CreatedAt).IsRequired();
        builder.Property(subscription => subscription.UpdatedAt).IsRequired();
        builder.Property(subscription => subscription.LastUsedAt);

        builder.HasIndex(subscription => subscription.UserId);
        builder.HasIndex(subscription => new { subscription.UserId, subscription.Endpoint })
            .IsUnique();
    }
}
