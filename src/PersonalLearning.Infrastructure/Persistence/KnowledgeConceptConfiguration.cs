using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class KnowledgeConceptConfiguration : IEntityTypeConfiguration<KnowledgeConcept>
{
    public void Configure(EntityTypeBuilder<KnowledgeConcept> builder)
    {
        builder.ToTable("knowledge_concepts");
        builder.HasKey(concept => concept.Id);
        builder.Property(concept => concept.UserId).IsRequired();
        builder.Property(concept => concept.Name).HasMaxLength(200).IsRequired();
        builder.Property(concept => concept.Definition).HasMaxLength(4_000).IsRequired();
        builder.Property(concept => concept.Explanation).HasMaxLength(4_000);
        builder.Property(concept => concept.Evidence).HasMaxLength(1_000).IsRequired();
        builder.Property(concept => concept.ApplicationEvidence)
            .HasMaxLength(KnowledgeConcept.MaxApplicationEvidenceLength);
        builder.Property(concept => concept.Confidence).IsRequired();
        builder.Property(concept => concept.ReviewStatus).HasConversion<string>().IsRequired();
        builder.Property(concept => concept.ReviewFlags)
            .HasConversion(
                flags => string.Join(',', flags.Select(flag => flag.ToString())),
                flags => string.IsNullOrEmpty(flags)
                    ? Array.Empty<KnowledgeReviewFlag>()
                    : flags.Split(',').Select(Enum.Parse<KnowledgeReviewFlag>).ToArray()
            )
            .HasColumnType("text");
        builder.HasOne<PersonalLearning.Domain.LearningSources.LearningSource>()
            .WithMany()
            .HasForeignKey(concept => concept.SourceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(concept => new { concept.UserId, concept.SourceId });
    }
}
