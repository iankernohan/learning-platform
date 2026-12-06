using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.ReviewSessions;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewSessionItemConfiguration : IEntityTypeConfiguration<ReviewSessionItem>
{
    public void Configure(EntityTypeBuilder<ReviewSessionItem> builder)
    {
        builder.ToTable("review_session_items");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.UserId).IsRequired();
        builder.Property(item => item.Prompt).HasMaxLength(2_000).IsRequired();
        builder.Property(item => item.ExerciseType).HasConversion<string>().IsRequired();
        builder.Property(item => item.IsNew).IsRequired();
        builder.Property(item => item.Answer).HasMaxLength(ReviewSessionItem.MaximumAnswerLength);
        builder.Property(item => item.FollowUpAnswer).HasMaxLength(ReviewSessionItem.MaximumAnswerLength);
        builder.Property(item => item.FollowUpTurnsJson);
        builder.Property(item => item.EvaluationJson);
        builder.HasIndex(item => new { item.SessionId, item.Order }).IsUnique();
        builder.HasIndex(item => new { item.SessionId, item.RetrievalItemId }).IsUnique();
        builder.HasIndex(item => new { item.UserId, item.IsNew });
        builder.HasAlternateKey(item => new { item.UserId, item.Id });
        builder.HasOne<RetrievalItem>()
            .WithMany()
            .HasForeignKey(item => item.RetrievalItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
