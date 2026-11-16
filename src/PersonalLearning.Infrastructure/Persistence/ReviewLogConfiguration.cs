using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewLogConfiguration : IEntityTypeConfiguration<ReviewLog>
{
    public void Configure(EntityTypeBuilder<ReviewLog> builder)
    {
        builder.ToTable("review_logs");
        builder.HasKey(log => log.Id);
        builder.Property(log => log.UserId).IsRequired();
        builder.Property(log => log.ReviewedAt).IsRequired();
        builder.Property(log => log.Prompt).HasMaxLength(2_000).IsRequired();
        builder.Property(log => log.ExerciseType).HasConversion<string>().IsRequired();
        builder.Property(log => log.Answer).HasMaxLength(ReviewSessionItem.MaximumAnswerLength).IsRequired();
        builder.Property(log => log.FollowUpAnswer).HasMaxLength(ReviewSessionItem.MaximumAnswerLength);
        builder.Property(log => log.EvaluationJson).IsRequired();
        builder.Property(log => log.SuggestedRating).IsRequired();
        builder.Property(log => log.ConfirmedRating).IsRequired();
        builder.Property(log => log.SchedulingStateJson).IsRequired();
        builder.HasIndex(log => log.ReviewSessionItemId).IsUnique();
        builder.HasIndex(log => new { log.UserId, log.ReviewedAt });
        builder.HasOne<ReviewSessionItem>()
            .WithMany()
            .HasForeignKey(log => new { log.UserId, log.ReviewSessionItemId })
            .HasPrincipalKey(item => new { item.UserId, item.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
