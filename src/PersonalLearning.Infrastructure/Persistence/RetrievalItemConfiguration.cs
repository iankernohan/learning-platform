using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemConfiguration : IEntityTypeConfiguration<RetrievalItem>
{
    public void Configure(EntityTypeBuilder<RetrievalItem> builder)
    {
        builder.ToTable("retrieval_items");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.UserId).IsRequired();
        builder.Property(item => item.Prompt).HasMaxLength(2_000).IsRequired();
        builder.Property(item => item.ExerciseType).HasConversion<string>().IsRequired();
        builder.Property(item => item.ReferenceAnswer).HasMaxLength(4_000).IsRequired();
        builder.Property(item => item.EvaluationRubric).HasMaxLength(4_000).IsRequired();
        builder.Property(item => item.IsActive).IsRequired();
        builder.Property(item => item.KnowledgeFingerprint).HasMaxLength(64).IsRequired();
        builder.Property(item => item.GenerationOrdinal).IsRequired();
        builder.Property(item => item.RelationshipEvidence).HasMaxLength(1_000);
        builder.HasOne<PersonalLearning.Domain.LearningSources.LearningSource>()
            .WithMany()
            .HasForeignKey(item => item.SourceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PersonalLearning.Domain.Knowledge.KnowledgeRelationship>()
            .WithMany()
            .HasForeignKey(item => item.RelationshipId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.ConceptLinks)
            .WithOne()
            .HasForeignKey(link => link.RetrievalItemId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => new { item.UserId, item.SourceId });
        builder.HasIndex(item => new
        {
            item.UserId,
            item.SourceId,
            item.KnowledgeFingerprint,
            item.GenerationOrdinal
        }).IsUnique();
    }
}
