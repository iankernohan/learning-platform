using Microsoft.EntityFrameworkCore;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.AiConsent;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.Notifications;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningDbContext(DbContextOptions<LearningDbContext> options) : DbContext(options)
{
    public DbSet<LearningSource> LearningSources => Set<LearningSource>();

    public DbSet<KnowledgeConcept> KnowledgeConcepts => Set<KnowledgeConcept>();

    public DbSet<KnowledgeRelationship> KnowledgeRelationships => Set<KnowledgeRelationship>();

    public DbSet<KnowledgeReviewEvent> KnowledgeReviewEvents => Set<KnowledgeReviewEvent>();

    public DbSet<RetrievalItem> RetrievalItems => Set<RetrievalItem>();

    public DbSet<RetrievalItemConcept> RetrievalItemConcepts => Set<RetrievalItemConcept>();

    public DbSet<RetrievalItemSchedulingStateRecord> RetrievalItemSchedulingStates =>
        Set<RetrievalItemSchedulingStateRecord>();

    public DbSet<ReviewSession> ReviewSessions => Set<ReviewSession>();

    public DbSet<ReviewSessionItem> ReviewSessionItems => Set<ReviewSessionItem>();

    public DbSet<ReviewLog> ReviewLogs => Set<ReviewLog>();

    public DbSet<ReviewPreferencesRecord> ReviewPreferences => Set<ReviewPreferencesRecord>();

    public DbSet<ReviewReminderDispatch> ReviewReminderDispatches => Set<ReviewReminderDispatch>();

    public DbSet<PushSubscriptionRecord> PushSubscriptions => Set<PushSubscriptionRecord>();

    public DbSet<ProviderConsentRecord> ProviderConsents => Set<ProviderConsentRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new LearningSourceConfiguration());
        modelBuilder.ApplyConfiguration(new KnowledgeConceptConfiguration());
        modelBuilder.ApplyConfiguration(new KnowledgeRelationshipConfiguration());
        modelBuilder.ApplyConfiguration(new KnowledgeReviewEventConfiguration());
        modelBuilder.ApplyConfiguration(new RetrievalItemConfiguration());
        modelBuilder.ApplyConfiguration(new RetrievalItemConceptConfiguration());
        modelBuilder.ApplyConfiguration(new RetrievalItemSchedulingStateConfiguration());
        modelBuilder.ApplyConfiguration(new ReviewSessionConfiguration());
        modelBuilder.ApplyConfiguration(new ReviewSessionItemConfiguration());
        modelBuilder.ApplyConfiguration(new ReviewLogConfiguration());
        modelBuilder.ApplyConfiguration(new ReviewPreferencesConfiguration());
        modelBuilder.ApplyConfiguration(new ReviewReminderDispatchConfiguration());
        modelBuilder.ApplyConfiguration(new PushSubscriptionConfiguration());
        modelBuilder.ApplyConfiguration(new ProviderConsentConfiguration());
    }
}
