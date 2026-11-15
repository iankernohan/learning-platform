using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class KnowledgeReviewEventConfiguration : IEntityTypeConfiguration<KnowledgeReviewEvent>
{
    public void Configure(EntityTypeBuilder<KnowledgeReviewEvent> builder)
    {
        builder.ToTable(
            "knowledge_review_events",
            table => table.HasCheckConstraint(
                "ck_knowledge_review_events_single_item",
                "(\"ConceptId\" IS NULL) <> (\"RelationshipId\" IS NULL)"));
        builder.HasKey(reviewEvent => reviewEvent.Id);
        builder.Property(reviewEvent => reviewEvent.UserId).IsRequired();
        builder.Property(reviewEvent => reviewEvent.Action).HasConversion<string>().IsRequired();
        builder.Property(reviewEvent => reviewEvent.Actor)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(KnowledgeReviewActor.User);
        builder.Property(reviewEvent => reviewEvent.OldValue).IsRequired();
        builder.Property(reviewEvent => reviewEvent.NewValue).IsRequired();
        builder.HasOne<PersonalLearning.Domain.LearningSources.LearningSource>()
            .WithMany()
            .HasForeignKey(reviewEvent => reviewEvent.SourceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<KnowledgeConcept>()
            .WithMany()
            .HasForeignKey(reviewEvent => reviewEvent.ConceptId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<KnowledgeRelationship>()
            .WithMany()
            .HasForeignKey(reviewEvent => reviewEvent.RelationshipId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(reviewEvent => new { reviewEvent.UserId, reviewEvent.SourceId, reviewEvent.CreatedAt });
    }
}
