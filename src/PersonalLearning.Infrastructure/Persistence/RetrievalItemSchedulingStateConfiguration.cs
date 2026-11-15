using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemSchedulingStateConfiguration : IEntityTypeConfiguration<RetrievalItemSchedulingStateRecord>
{
    public void Configure(EntityTypeBuilder<RetrievalItemSchedulingStateRecord> builder)
    {
        builder.ToTable("retrieval_item_scheduling_states");
        builder.HasKey(state => state.RetrievalItemId);
        builder.Property(state => state.CardId).IsRequired();
        builder.Property(state => state.State).IsRequired();
        builder.Property(state => state.Due).IsRequired();
        builder.HasOne<PersonalLearning.Domain.RetrievalItems.RetrievalItem>()
            .WithOne()
            .HasForeignKey<RetrievalItemSchedulingStateRecord>(state => state.RetrievalItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
