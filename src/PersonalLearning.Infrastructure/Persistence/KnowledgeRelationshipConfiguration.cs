using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class KnowledgeRelationshipConfiguration : IEntityTypeConfiguration<KnowledgeRelationship>
{
    public void Configure(EntityTypeBuilder<KnowledgeRelationship> builder)
    {
        builder.ToTable("knowledge_relationships");
        builder.HasKey(relationship => relationship.Id);
        builder.Property(relationship => relationship.UserId).IsRequired();
        builder.Property(relationship => relationship.Type).HasConversion<string>().IsRequired();
        builder.Property(relationship => relationship.Evidence).HasMaxLength(1_000).IsRequired();
        builder.Property(relationship => relationship.Confidence).IsRequired();
        builder.Property(relationship => relationship.ReviewStatus).HasConversion<string>().IsRequired();
        builder.Property(relationship => relationship.ReviewFlags)
            .HasConversion(
                flags => string.Join(',', flags.Select(flag => flag.ToString())),
                flags => string.IsNullOrEmpty(flags)
                    ? Array.Empty<KnowledgeReviewFlag>()
                    : flags.Split(',').Select(Enum.Parse<KnowledgeReviewFlag>).ToArray()
            )
            .HasColumnType("text");
        builder.HasOne<PersonalLearning.Domain.LearningSources.LearningSource>()
            .WithMany()
            .HasForeignKey(relationship => relationship.SourceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<KnowledgeConcept>()
            .WithMany()
            .HasForeignKey(relationship => relationship.FromConceptId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<KnowledgeConcept>()
            .WithMany()
            .HasForeignKey(relationship => relationship.ToConceptId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(relationship => new { relationship.UserId, relationship.SourceId });
        builder.HasIndex(relationship => new
        {
            relationship.SourceId,
            relationship.FromConceptId,
            relationship.ToConceptId,
            relationship.Type
        }).IsUnique();
    }
}
