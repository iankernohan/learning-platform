using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewPreferencesConfiguration : IEntityTypeConfiguration<ReviewPreferencesRecord>
{
    public void Configure(EntityTypeBuilder<ReviewPreferencesRecord> builder)
    {
        builder.ToTable("review_preferences", table =>
        {
            table.HasCheckConstraint(
                "CK_review_preferences_target_duration",
                "\"TargetDurationMinutes\" BETWEEN 1 AND 120");
            table.HasCheckConstraint(
                "CK_review_preferences_maximum_due_items",
                "\"MaximumDueItemsPerSession\" BETWEEN 1 AND 100");
            table.HasCheckConstraint(
                "CK_review_preferences_maximum_new_items",
                "\"MaximumNewItemsPerUtcDay\" BETWEEN 0 AND 50");
            table.HasCheckConstraint(
                "CK_review_preferences_desired_retention",
                "\"DesiredRetention\" BETWEEN 0.7 AND 0.99");
            table.HasCheckConstraint(
                "CK_review_preferences_reminder_hour_local",
                "\"ReminderHourLocal\" BETWEEN 0 AND 23");
        });
        builder.HasKey(preferences => preferences.UserId);
        builder.Property(preferences => preferences.UserId).IsRequired();
        builder.Property(preferences => preferences.TargetDurationMinutes).IsRequired();
        builder.Property(preferences => preferences.MaximumDueItemsPerSession).IsRequired();
        builder.Property(preferences => preferences.MaximumNewItemsPerUtcDay).IsRequired();
        builder.Property(preferences => preferences.DesiredRetention).IsRequired();
        builder.Property(preferences => preferences.EmailRemindersEnabled)
            .IsRequired()
            .HasDefaultValue(false);
        builder.Property(preferences => preferences.ReminderEmail)
            .HasMaxLength(320);
        builder.Property(preferences => preferences.ReminderTimeZone)
            .IsRequired()
            .HasMaxLength(100)
            .HasDefaultValue(ReviewPreferencesRecord.DefaultReminderTimeZone);
        builder.Property(preferences => preferences.ReminderHourLocal)
            .IsRequired()
            .HasDefaultValue(ReviewPreferencesRecord.DefaultReminderHourLocal);
        builder.Property(preferences => preferences.PushRemindersEnabled)
            .IsRequired()
            .HasDefaultValue(false);
    }
}
