using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;
using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class LearningSourcesApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task SourceEndpointsRequireAuthentication()
    {
        await using var factory = new SourceApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();

        var createResponse = await client.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", "notes"));
        var listResponse = await client.GetAsync("/api/v1/sources");
        var deleteResponse = await client.DeleteAsync($"/api/v1/sources/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, listResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deleteResponse.StatusCode);
    }

    [PostgresFact]
    public async Task CreatePersistsExactContentAndMetadataAndListsOnlyCurrentUsersSources()
    {
        const string userId = "source-owner";
        const string originalText = "  Notes\r\nwith\ttabs and unicode: café 🧠  ";
        await using var factory = new SourceApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken(userId));

        using var createResponse = await client.PostAsync(
            "/api/v1/sources",
            new StringContent(
                """{"originalText":"  Notes\r\nwith\ttabs and unicode: café 🧠  ","subject":"Biology","topic":"Cells","source":"Lecture notes","tags":["biology","exam"],"userId":"someone-else"}""",
                Encoding.UTF8,
                "application/json"));
        var createBody = await createResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var created = JsonDocument.Parse(createBody);
        Assert.Equal(originalText, created.RootElement.GetProperty("originalText").GetString());
        Assert.Equal("Biology", created.RootElement.GetProperty("subject").GetString());
        Assert.Equal("Cells", created.RootElement.GetProperty("topic").GetString());
        Assert.Equal("Lecture notes", created.RootElement.GetProperty("source").GetString());
        Assert.Equal(
            new[] { "biology", "exam" },
            created.RootElement.GetProperty("tags").EnumerateArray().Select(tag => tag.GetString()));

        using var ownerResponse = await client.GetAsync("/api/v1/sources");
        var ownerBody = await ownerResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        using var ownerSources = JsonDocument.Parse(ownerBody);
        Assert.Equal(1, ownerSources.RootElement.GetProperty("totalCount").GetInt64());
        Assert.Equal(
            originalText,
            ownerSources.RootElement.GetProperty("items")[0].GetProperty("originalText").GetString());

        using var otherUserClient = factory.CreateClient();
        otherUserClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("different-user"));
        using var otherUserResponse = await otherUserClient.GetAsync("/api/v1/sources");
        using var otherUserSources = JsonDocument.Parse(await otherUserResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, otherUserResponse.StatusCode);
        Assert.Equal(0, otherUserSources.RootElement.GetProperty("totalCount").GetInt64());
        Assert.Empty(otherUserSources.RootElement.GetProperty("items").EnumerateArray());
    }

    [PostgresFact]
    public async Task CreateAllowsOmittedMetadataAndRejectsWhitespaceOnlyContent()
    {
        await using var factory = new SourceApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("optional-metadata-user"));

        using var createResponse = await client.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", "Learning material"));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        using var invalidResponse = await client.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", " \t\r\n"));
        using var invalidBody = JsonDocument.Parse(await invalidResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Null(created.RootElement.GetProperty("subject").GetString());
        Assert.Null(created.RootElement.GetProperty("topic").GetString());
        Assert.Null(created.RootElement.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, created.RootElement.GetProperty("tags").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
        Assert.True(invalidBody.RootElement.TryGetProperty("errors", out _));
        Assert.True(invalidBody.RootElement.GetProperty("errors").TryGetProperty("originalText", out _));
    }

    [PostgresFact]
    public async Task ListPaginatesAndValidatesPageParameters()
    {
        await using var factory = new SourceApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("pagination-user"));

        foreach (var text in new[] { "first", "second", "third" })
        {
            using var response = await client.PostAsync("/api/v1/sources", JsonContent("originalText", text));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using var pageResponse = await client.GetAsync("/api/v1/sources?limit=1&offset=1");
        using var page = JsonDocument.Parse(await pageResponse.Content.ReadAsStringAsync());
        using var invalidPageResponse = await client.GetAsync("/api/v1/sources?limit=101");

        Assert.Equal(HttpStatusCode.OK, pageResponse.StatusCode);
        Assert.Equal(3, page.RootElement.GetProperty("totalCount").GetInt64());
        Assert.Equal(1, page.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, invalidPageResponse.StatusCode);
    }

    [PostgresFact]
    public async Task DeleteReturnsNotFoundForMissingOrOtherUsersSourceAndDeletesUnprocessedSource()
    {
        await using var factory = new SourceApiFactory();
        using var ownerClient = await factory.CreateDatabaseClientAsync();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner-user"));

        using var createResponse = await ownerClient.PostAsync("/api/v1/sources", JsonContent("originalText", "Owner note"));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();

        using var missingResponse = await ownerClient.DeleteAsync($"/api/v1/sources/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);

        using var otherClient = factory.CreateClient();
        otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var crossUserResponse = await otherClient.DeleteAsync($"/api/v1/sources/{sourceId}");
        Assert.Equal(HttpStatusCode.NotFound, crossUserResponse.StatusCode);

        using var ownerListBeforeDelete = await ownerClient.GetAsync("/api/v1/sources");
        using var listBefore = JsonDocument.Parse(await ownerListBeforeDelete.Content.ReadAsStringAsync());
        Assert.Equal(1, listBefore.RootElement.GetProperty("totalCount").GetInt64());

        using var deleteResponse = await ownerClient.DeleteAsync($"/api/v1/sources/{sourceId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        using var ownerListAfterDelete = await ownerClient.GetAsync("/api/v1/sources");
        using var listAfter = JsonDocument.Parse(await ownerListAfterDelete.Content.ReadAsStringAsync());
        Assert.Equal(0, listAfter.RootElement.GetProperty("totalCount").GetInt64());
    }

    [PostgresFact]
    public async Task DeleteHardDeletesProcessedSourceAndReviewedSessionsWhilePreservingUnrelatedData()
    {
        const string ownerId = "delete-owner";
        const string otherId = "delete-other";
        var now = DateTimeOffset.UtcNow;

        await using var factory = new SourceApiFactory();
        using var ownerClient = await factory.CreateDatabaseClientAsync();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken(ownerId));

        Guid targetSourceId;
        Guid keptSourceId;
        Guid otherUserSourceId;
        Guid singleSourceSessionId;
        Guid mixedSourceSessionId;
        Guid keptItemId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LearningDbContext>();

            var targetSource = new LearningSource(ownerId, "Target notes about FSRS and spaced repetition.");
            var keptSource = new LearningSource(ownerId, "Kept notes about active recall.");
            var otherUserSource = new LearningSource(otherId, "Other user notes.");
            targetSourceId = targetSource.Id;
            keptSourceId = keptSource.Id;
            otherUserSourceId = otherUserSource.Id;
            db.LearningSources.AddRange(targetSource, keptSource, otherUserSource);

            var c1 = new KnowledgeConcept(ownerId, targetSource.Id, "FSRS", "Free Spaced Repetition Scheduler", null, "FSRS", 0.95, [], now);
            var c2 = new KnowledgeConcept(ownerId, targetSource.Id, "Retention", "Ability to recall over time", null, "spaced repetition", 0.9, [], now);
            var keptConcept = new KnowledgeConcept(ownerId, keptSource.Id, "Active Recall", "Retrieving from memory", null, "active recall", 0.95, [], now);
            db.KnowledgeConcepts.AddRange(c1, c2, keptConcept);

            var rel = new KnowledgeRelationship(ownerId, targetSource.Id, c1.Id, c2.Id, KnowledgeRelationshipType.RelatedTo, "FSRS and spaced repetition", 0.9, [], now);
            db.KnowledgeRelationships.Add(rel);

            db.KnowledgeReviewEvents.Add(new KnowledgeReviewEvent(
                ownerId,
                targetSource.Id,
                c1.Id,
                null,
                KnowledgeReviewAction.AutoAccept,
                KnowledgeReviewActor.System,
                "NeedsReview",
                "Accepted",
                null,
                now));

            var targetItem1 = new RetrievalItem(
                ownerId,
                targetSource.Id,
                "What does FSRS stand for?",
                RetrievalExerciseType.Recall,
                "Free Spaced Repetition Scheduler",
                "Mention spaced repetition scheduler.",
                new string('a', 64),
                0,
                [new RetrievalItemConcept(c1.Id, "FSRS")],
                now);

            var targetItem2 = new RetrievalItem(
                ownerId,
                targetSource.Id,
                "How does FSRS support retention?",
                RetrievalExerciseType.Connection,
                "It schedules reviews to support retention.",
                "Connect FSRS and retention.",
                new string('b', 64),
                1,
                [new RetrievalItemConcept(c1.Id, "FSRS"), new RetrievalItemConcept(c2.Id, "spaced repetition")],
                now,
                relationshipId: rel.Id,
                relationshipEvidence: "FSRS and spaced repetition");

            var keptItem = new RetrievalItem(
                ownerId,
                keptSource.Id,
                "What is active recall?",
                RetrievalExerciseType.Recall,
                "Retrieving knowledge from memory.",
                "Mention retrieval from memory.",
                new string('c', 64),
                0,
                [new RetrievalItemConcept(keptConcept.Id, "active recall")],
                now);
            keptItemId = keptItem.Id;

            db.RetrievalItems.AddRange(targetItem1, targetItem2, keptItem);
            db.RetrievalItemSchedulingStates.AddRange(
                RetrievalItemSchedulingStateRecord.From(targetItem1.Id, new SchedulingState(targetItem1.Id, SchedulingCardState.New, null, null, null, now.AddDays(1), null)),
                RetrievalItemSchedulingStateRecord.From(targetItem2.Id, new SchedulingState(targetItem2.Id, SchedulingCardState.New, null, null, null, now.AddDays(1), null)),
                RetrievalItemSchedulingStateRecord.From(keptItem.Id, new SchedulingState(keptItem.Id, SchedulingCardState.New, null, null, null, now.AddDays(1), null)));

            // Single-source session referencing only targetSource
            var singleSession = new ReviewSession(ownerId, now);
            singleSourceSessionId = singleSession.Id;
            var singleSessionItem = new ReviewSessionItem(singleSession.Id, ownerId, targetItem1.Id, 0, targetItem1.Prompt, targetItem1.ExerciseType, true);
            singleSessionItem.SetEvaluation("My answer", null, "{}");
            singleSession.AddItem(singleSessionItem);
            singleSession.CompleteCurrentItem(singleSessionItem, now);
            db.ReviewSessions.Add(singleSession);
            db.ReviewLogs.Add(new ReviewLog(
                ownerId,
                singleSessionItem.Id,
                targetItem1.Id,
                now,
                targetItem1.Prompt,
                targetItem1.ExerciseType,
                "My answer",
                null,
                "{}",
                "Good",
                "Good",
                "{}"));

            // Mixed-source session: item 0 (target, completed), item 1 (kept, uncompleted), item 2 (target, uncompleted)
            var mixedSession = new ReviewSession(ownerId, now);
            mixedSourceSessionId = mixedSession.Id;
            var mixedItem0 = new ReviewSessionItem(mixedSession.Id, ownerId, targetItem1.Id, 0, targetItem1.Prompt, targetItem1.ExerciseType, false);
            var mixedItem1 = new ReviewSessionItem(mixedSession.Id, ownerId, keptItem.Id, 1, keptItem.Prompt, keptItem.ExerciseType, false);
            var mixedItem2 = new ReviewSessionItem(mixedSession.Id, ownerId, targetItem2.Id, 2, targetItem2.Prompt, targetItem2.ExerciseType, true);
            mixedItem0.SetEvaluation("Mixed answer", null, "{}");
            mixedSession.AddItem(mixedItem0);
            mixedSession.AddItem(mixedItem1);
            mixedSession.AddItem(mixedItem2);
            mixedSession.CompleteCurrentItem(mixedItem0, now);
            db.ReviewSessions.Add(mixedSession);
            db.ReviewLogs.Add(new ReviewLog(
                ownerId,
                mixedItem0.Id,
                targetItem1.Id,
                now,
                targetItem1.Prompt,
                targetItem1.ExerciseType,
                "Mixed answer",
                null,
                "{}",
                "Good",
                "Good",
                "{}"));

            await db.SaveChangesAsync();
        }

        using var deleteResponse = await ownerClient.DeleteAsync($"/api/v1/sources/{targetSourceId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        await using (var verifyScope = factory.Services.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<LearningDbContext>();

            Assert.False(await db.LearningSources.AnyAsync(s => s.Id == targetSourceId));
            Assert.False(await db.KnowledgeConcepts.AnyAsync(c => c.SourceId == targetSourceId));
            Assert.False(await db.KnowledgeRelationships.AnyAsync(r => r.SourceId == targetSourceId));
            Assert.False(await db.KnowledgeReviewEvents.AnyAsync(e => e.SourceId == targetSourceId));
            Assert.False(await db.RetrievalItems.AnyAsync(i => i.SourceId == targetSourceId));
            Assert.False(await db.ReviewSessions.AnyAsync(s => s.Id == singleSourceSessionId));

            Assert.True(await db.LearningSources.AnyAsync(s => s.Id == keptSourceId));
            Assert.True(await db.LearningSources.AnyAsync(s => s.Id == otherUserSourceId));
            Assert.True(await db.RetrievalItems.AnyAsync(i => i.Id == keptItemId));

            var remainingMixedSession = await db.ReviewSessions
                .Include(s => s.Items)
                .SingleAsync(s => s.Id == mixedSourceSessionId);
            Assert.Null(remainingMixedSession.CompletedAt);
            Assert.Equal(0, remainingMixedSession.CurrentItemIndex);
            var remainingItem = Assert.Single(remainingMixedSession.Items);
            Assert.Equal(keptItemId, remainingItem.RetrievalItemId);
            Assert.Equal(0, remainingItem.Order);
        }
    }

    [PostgresFact]
    public async Task ListReturnsPipelineSummariesAndSupportsQueryAndStatusFiltering()
    {
        const string ownerId = "summary-owner";
        var now = DateTimeOffset.UtcNow;
        var nextDue = now.AddHours(12);

        await using var factory = new SourceApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken(ownerId));

        Guid flaggedSourceId;
        Guid unprocessedSourceId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LearningDbContext>();

            var flaggedSource = new LearningSource(ownerId, "Wave interference optics notes", "Physics", "Optics", "Textbook", ["waves"]);
            var attemptId = Guid.NewGuid();
            flaggedSource.StartProcessing(attemptId, now.AddMinutes(-2), now.AddMinutes(5));
            flaggedSource.CompleteProcessing(attemptId, now.AddMinutes(-1));

            var unprocessedSource = new LearningSource(ownerId, "Unprocessed history outline", "History", "Rome", null, ["ancient"]);
            flaggedSourceId = flaggedSource.Id;
            unprocessedSourceId = unprocessedSource.Id;
            db.LearningSources.AddRange(flaggedSource, unprocessedSource);

            var flaggedConcept = new KnowledgeConcept(ownerId, flaggedSource.Id, "Interference", "Wave superposition", null, "Wave interference", 0.7, [KnowledgeReviewFlag.Ambiguous], now);
            db.KnowledgeConcepts.Add(flaggedConcept);

            var retrievalItem = new RetrievalItem(
                ownerId,
                flaggedSource.Id,
                "What is wave interference?",
                RetrievalExerciseType.Recall,
                "Superposition of overlapping waves.",
                "Mention superposition.",
                new string('b', 64),
                0,
                [new RetrievalItemConcept(flaggedConcept.Id, "Wave interference")],
                now);
            db.RetrievalItems.Add(retrievalItem);
            db.RetrievalItemSchedulingStates.Add(RetrievalItemSchedulingStateRecord.From(
                retrievalItem.Id,
                new SchedulingState(retrievalItem.Id, SchedulingCardState.New, null, null, null, nextDue, null)));

            await db.SaveChangesAsync();
        }

        using var allResponse = await client.GetAsync("/api/v1/sources");
        Assert.Equal(HttpStatusCode.OK, allResponse.StatusCode);
        using var allDoc = JsonDocument.Parse(await allResponse.Content.ReadAsStringAsync());
        var flaggedEntry = allDoc.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == flaggedSourceId);
        Assert.Equal(1, flaggedEntry.GetProperty("conceptCount").GetInt32());
        Assert.Equal(1, flaggedEntry.GetProperty("needsReviewCount").GetInt32());
        Assert.Equal(1, flaggedEntry.GetProperty("activeRetrievalItemCount").GetInt32());
        Assert.Equal(0, flaggedEntry.GetProperty("reviewCount").GetInt32());
        Assert.Equal(JsonValueKind.String, flaggedEntry.GetProperty("nextDueAt").ValueKind);

        using var needsReviewResponse = await client.GetAsync("/api/v1/sources?status=needs-review");
        Assert.Equal(HttpStatusCode.OK, needsReviewResponse.StatusCode);
        using var needsReviewDoc = JsonDocument.Parse(await needsReviewResponse.Content.ReadAsStringAsync());
        Assert.Equal(1, needsReviewDoc.RootElement.GetProperty("totalCount").GetInt64());
        Assert.Equal(flaggedSourceId, needsReviewDoc.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());

        using var unprocessedResponse = await client.GetAsync("/api/v1/sources?status=unprocessed");
        Assert.Equal(HttpStatusCode.OK, unprocessedResponse.StatusCode);
        using var unprocessedDoc = JsonDocument.Parse(await unprocessedResponse.Content.ReadAsStringAsync());
        Assert.Equal(1, unprocessedDoc.RootElement.GetProperty("totalCount").GetInt64());
        Assert.Equal(unprocessedSourceId, unprocessedDoc.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());

        using var queryResponse = await client.GetAsync("/api/v1/sources?q=waves");
        Assert.Equal(HttpStatusCode.OK, queryResponse.StatusCode);
        using var queryDoc = JsonDocument.Parse(await queryResponse.Content.ReadAsStringAsync());
        Assert.Equal(1, queryDoc.RootElement.GetProperty("totalCount").GetInt64());
        Assert.Equal(flaggedSourceId, queryDoc.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());

        using var invalidStatusResponse = await client.GetAsync("/api/v1/sources?status=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatusResponse.StatusCode);
    }

    private static StringContent JsonContent(string propertyName, string value)
    {
        return new StringContent(
            JsonSerializer.Serialize(new Dictionary<string, string> { [propertyName] = value }, JsonOptions),
            Encoding.UTF8,
            "application/json");
    }

    private sealed class SourceApiFactory : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private const string Issuer = "https://sources.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly string _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        private string? _testConnectionString;
        private string? _schema;

        public async Task<HttpClient> CreateDatabaseClientAsync()
        {
            _schema = $"learning_source_tests_{Guid.NewGuid():N}";
            await using (var connection = new NpgsqlConnection(_adminConnectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $"CREATE SCHEMA \"{_schema}\"";
                await command.ExecuteNonQueryAsync();
            }

            _testConnectionString = new NpgsqlConnectionStringBuilder(_adminConnectionString)
            {
                SearchPath = _schema
            }.ConnectionString;

            var client = CreateClient();
            await using var scope = Services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            await dbContext.Database.MigrateAsync();
            return client;
        }

        public string CreateToken(string subject)
        {
            var credentials = new SigningCredentials(
                new SymmetricSecurityKey(_signingKey),
                SecurityAlgorithms.HmacSha256);
            var now = DateTime.UtcNow;
            var token = new JwtSecurityToken(
                Issuer,
                Audience,
                [new Claim("sub", subject)],
                now.AddMinutes(-1),
                now.AddMinutes(5),
                credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Issuer", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("Authentication:SigningKey", Convert.ToBase64String(_signingKey));
            builder.UseSetting("ConnectionStrings:PersonalLearning", _testConnectionString);
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();

            if (_schema is null)
            {
                return;
            }

            await using var connection = new NpgsqlConnection(_adminConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"DROP SCHEMA \"{_schema}\" CASCADE";
            await command.ExecuteNonQueryAsync();
        }
    }
}
