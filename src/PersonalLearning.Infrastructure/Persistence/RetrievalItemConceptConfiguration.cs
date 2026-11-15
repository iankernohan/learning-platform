using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemConceptConfiguration : IEntityTypeConfiguration<RetrievalItemConcept>
{
    public void Configure(EntityTypeBuilder<RetrievalItemConcept> builder)
    {
        builder.ToTable("retrieval_item_concepts");
        builder.HasKey(link => new { link.RetrievalItemId, link.ConceptId });
        builder.Property(link => link.Evidence).HasMaxLength(1_000).IsRequired();
        builder.HasOne<PersonalLearning.Domain.Knowledge.KnowledgeConcept>()
            .WithMany()
            .HasForeignKey(link => link.ConceptId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
