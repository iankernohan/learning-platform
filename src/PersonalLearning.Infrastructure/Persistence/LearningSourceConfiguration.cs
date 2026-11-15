using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningSourceConfiguration : IEntityTypeConfiguration<LearningSource>
{
    public void Configure(EntityTypeBuilder<LearningSource> builder)
    {
        builder.ToTable("learning_sources");
        builder.HasKey(source => source.Id);
        builder.Property(source => source.UserId).IsRequired();
        builder.Property(source => source.OriginalContent).IsRequired();
        builder.HasIndex(source => new { source.UserId, source.CreatedAt, source.Id });
    }
}
