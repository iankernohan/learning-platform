using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class SchedulingPersistenceTests
{
    [PostgresFact]
    public async Task MigrationBackfillsExistingItemsWithoutChangingTheirSourceOrProvenance()
    {
        var adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        var schema = $"scheduling_tests_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(adminConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE SCHEMA \"{schema}\"";
            await command.ExecuteNonQueryAsync();
        }

        try
        {
            var connectionString = new NpgsqlConnectionStringBuilder(adminConnectionString)
            {
                SearchPath = schema
            }.ConnectionString;
            var options = new DbContextOptionsBuilder<LearningDbContext>()
                .UseNpgsql(connectionString)
                .Options;
            var createdAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var source = new LearningSource("owner", "Original source excerpt.");
            var concept = new KnowledgeConcept(
                "owner",
                source.Id,
                "Concept",
                "A definition.",
                null,
                "Original source excerpt.",
                1,
                [],
                createdAt);
            var item = new RetrievalItem(
                "owner",
                source.Id,
                "A question?",
                RetrievalExerciseType.Recall,
                "An answer.",
                "A rubric.",
                new string('a', 64),
                0,
                [new RetrievalItemConcept(concept.Id, "Original source excerpt.")],
                createdAt);

            await using var dbContext = new LearningDbContext(options);
            await dbContext.Database.MigrateAsync("20261115214942_AddKnowledgeConceptApplicationEvidence");
            dbContext.AddRange(source, concept, item);
            await dbContext.SaveChangesAsync();

            await dbContext.Database.MigrateAsync();
            dbContext.ChangeTracker.Clear();

            var persistedState = await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == item.Id);
            var state = persistedState.ToSchedulingState();
            var restoredItem = await dbContext.RetrievalItems
                .Include(retrievalItem => retrievalItem.ConceptLinks)
                .SingleAsync(retrievalItem => retrievalItem.Id == item.Id);
            var restoredSource = await dbContext.LearningSources.SingleAsync(restored => restored.Id == source.Id);

            Assert.NotNull(state);
            Assert.Equal(item.Id, state.CardId);
            Assert.Equal(SchedulingCardState.New, state.State);
            Assert.Null(state.Step);
            Assert.Null(state.Stability);
            Assert.Null(state.Difficulty);
            Assert.Equal(createdAt, state.Due);
            Assert.Null(state.LastReview);
            Assert.Equal(item.Prompt, restoredItem.Prompt);
            Assert.Equal("Original source excerpt.", Assert.Single(restoredItem.ConceptLinks).Evidence);
            Assert.Equal("Original source excerpt.", restoredSource.OriginalContent);
        }
        finally
        {
            await using var connection = new NpgsqlConnection(adminConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"DROP SCHEMA \"{schema}\" CASCADE";
            await command.ExecuteNonQueryAsync();
        }
    }
}
