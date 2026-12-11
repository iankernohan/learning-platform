using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewReminderDispatchConfiguration : IEntityTypeConfiguration<ReviewReminderDispatch>
{
    public void Configure(EntityTypeBuilder<ReviewReminderDispatch> builder)
    {
        builder.ToTable("review_reminder_dispatches");
        builder.HasKey(dispatch => dispatch.Id);
        builder.Property(dispatch => dispatch.Id).ValueGeneratedNever();
        builder.Property(dispatch => dispatch.UserId).IsRequired();
        builder.Property(dispatch => dispatch.DispatchDate).IsRequired();
        builder.Property(dispatch => dispatch.Channel)
            .IsRequired()
            .HasMaxLength(ReviewReminderDispatch.MaxChannelLength)
            .HasDefaultValue(ReviewReminderDispatch.EmailChannel);
        builder.Property(dispatch => dispatch.DueCount).IsRequired();
        builder.Property(dispatch => dispatch.OverdueCount).IsRequired();
        builder.Property(dispatch => dispatch.TopicCount).IsRequired();
        builder.Property(dispatch => dispatch.DispatchedAt).IsRequired();
        builder.Property(dispatch => dispatch.LatestDueAtNotified).IsRequired();
        builder.HasIndex(dispatch => new
        {
            dispatch.UserId,
            dispatch.DispatchDate,
            dispatch.Channel,
            dispatch.LatestDueAtNotified
        })
            .IsUnique()
            .HasDatabaseName("IX_review_reminder_dispatches_watermark");
    }
}
