using Microsoft.EntityFrameworkCore;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningDbContext(DbContextOptions<LearningDbContext> options) : DbContext(options)
{
    public DbSet<LearningSource> LearningSources => Set<LearningSource>();

    public DbSet<KnowledgeConcept> KnowledgeConcepts => Set<KnowledgeConcept>();

    public DbSet<KnowledgeRelationship> KnowledgeRelationships => Set<KnowledgeRelationship>();

    public DbSet<KnowledgeReviewEvent> KnowledgeReviewEvents => Set<KnowledgeReviewEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new LearningSourceConfiguration());
        modelBuilder.ApplyConfiguration(new KnowledgeConceptConfiguration());
        modelBuilder.ApplyConfiguration(new KnowledgeRelationshipConfiguration());
        modelBuilder.ApplyConfiguration(new KnowledgeReviewEventConfiguration());
    }
}
