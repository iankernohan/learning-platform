using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewSessionConfiguration : IEntityTypeConfiguration<ReviewSession>
{
    public void Configure(EntityTypeBuilder<ReviewSession> builder)
    {
        builder.ToTable("review_sessions");
        builder.HasKey(session => session.Id);
        builder.Property(session => session.UserId).IsRequired();
        builder.Property(session => session.StartedAt).IsRequired();
        builder.Property(session => session.CurrentItemIndex).IsRequired();
        builder.HasAlternateKey(session => new { session.UserId, session.Id });
        builder.HasIndex(session => new { session.UserId, session.CompletedAt });
        builder.HasMany(session => session.Items)
            .WithOne()
            .HasForeignKey(item => new { item.UserId, item.SessionId })
            .HasPrincipalKey(session => new { session.UserId, session.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
