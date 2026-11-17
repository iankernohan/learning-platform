using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Infrastructure.Persistence;
using PersonalLearning.Infrastructure.Scheduling;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class ReviewSessionsApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string SourceText = "A neural network learns patterns from examples.";

    [PostgresFact]
    public async Task AnswerConfirmationIsOwnedIdempotentAndLeavesUnfinishedItemsDue()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemIds = await SeedItemsAsync(factory, "owner", count: 2);

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var current = started.RootElement.GetProperty("currentItem");
        var sessionItemId = current.GetProperty("sessionItemId").GetGuid();
        var retrievalItemId = current.GetProperty("retrievalItemId").GetGuid();
        Assert.Contains(retrievalItemId, itemIds);
        await using var initialStateScope = factory.Services.CreateAsyncScope();
        var initialDbContext = initialStateScope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var initialStates = await initialDbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .Where(state => itemIds.Contains(state.RetrievalItemId))
            .ToDictionaryAsync(state => state.RetrievalItemId, state => state.ToSchedulingState());

        var submissions = await Task.WhenAll(
            SubmitAsync(owner, sessionId, sessionItemId, "A model that learns patterns."),
            SubmitAsync(owner, sessionId, sessionItemId, "A model that learns patterns."));
        using var answer = submissions[0];
        using var retry = submissions[1];
        using var answerResponse = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.All(submissions, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var answerState = answerResponse.RootElement.GetProperty("currentItem");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("A model that learns patterns.", answerState.GetProperty("answer").GetString());
        var evaluation = answerState.GetProperty("evaluation");
        Assert.Contains(
            "Your answer is correct based on the approved material.",
            evaluation.GetProperty("feedback").GetString(),
            StringComparison.Ordinal);
        Assert.Contains(
            "Compare your answer with this approved evidence:",
            evaluation.GetProperty("feedback").GetString(),
            StringComparison.Ordinal);
        Assert.Contains(
            SourceText,
            evaluation.GetProperty("feedback").GetString(),
            StringComparison.Ordinal);
        Assert.Equal(
            "Good",
            evaluation.GetProperty("suggestedRating").GetString());
        Assert.Null(evaluation.GetProperty("followUpQuestion").GetString());
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        await using (var afterAnswerScope = factory.Services.CreateAsyncScope())
        {
            var afterAnswerDbContext = afterAnswerScope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var state = await afterAnswerDbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(record => record.RetrievalItemId == retrievalItemId);
            Assert.Equal(initialStates[retrievalItemId], state.ToSchedulingState());
        }

        using var answerRetry = await SubmitAsync(owner, sessionId, sessionItemId, "A model that learns patterns.");
        Assert.Equal(HttpStatusCode.OK, answerRetry.StatusCode);

        var concurrentConfirmations = await Task.WhenAll(
            ConfirmAsync(owner, sessionId, sessionItemId, "Hard"),
            ConfirmAsync(owner, sessionId, sessionItemId, "Hard"));
        Assert.All(concurrentConfirmations, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        using var staleAnswer = await owner.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer = "stale", isFollowUp = false }));
        using var conflictingRating = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        Assert.Equal(HttpStatusCode.Conflict, staleAnswer.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflictingRating.StatusCode);

        using var historyResponse = await owner.GetAsync("/api/v1/review-sessions/history");
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        Assert.Equal(1, history.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(
            "Hard",
            history.RootElement.GetProperty("items")[0].GetProperty("confirmedRating").GetString());
        Assert.Equal(
            "A model that learns patterns.",
            history.RootElement.GetProperty("items")[0].GetProperty("answer").GetString());

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var crossUserSession = await otherUser.GetAsync($"/api/v1/review-sessions/{sessionId}");
        using var crossUserAnswer = await otherUser.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer = "private", isFollowUp = false }));
        using var crossUserHistory = await otherUser.GetAsync("/api/v1/review-sessions/history");
        using var crossUserHistoryBody = JsonDocument.Parse(await crossUserHistory.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, crossUserSession.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserAnswer.StatusCode);
        Assert.Equal(0, crossUserHistoryBody.RootElement.GetProperty("items").GetArrayLength());

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        Assert.Single(await dbContext.ReviewLogs.AsNoTracking().ToArrayAsync());
        var completedState = await dbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(state => state.RetrievalItemId == retrievalItemId);
        var unfinishedItemId = itemIds.Single(id => id != retrievalItemId);
        var unfinishedState = await dbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(state => state.RetrievalItemId == unfinishedItemId);
        Assert.NotEqual(initialStates[retrievalItemId], completedState.ToSchedulingState());
        Assert.NotNull(completedState.LastReview);
        Assert.Equal(initialStates[unfinishedItemId], unfinishedState.ToSchedulingState());
        using var resume = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var resumed = JsonDocument.Parse(await resume.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, resume.StatusCode);
        Assert.Equal(sessionId, resumed.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            unfinishedItemId,
            resumed.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());
    }

    [PostgresFact]
    public async Task UnavailableDefaultEvaluatorReturnsClearErrorWithoutPersistingAnswerOrChangingSchedule()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemIds = await SeedItemsAsync(factory, "owner", count: 1);
        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var current = started.RootElement.GetProperty("currentItem");
        var sessionItemId = current.GetProperty("sessionItemId").GetGuid();
        var retrievalItemId = current.GetProperty("retrievalItemId").GetGuid();

        using var answer = await owner.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer = "private answer", isFollowUp = false }));
        var error = await answer.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
        Assert.Contains("evaluation is currently unavailable", error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private answer", error, StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var item = await dbContext.ReviewSessionItems.SingleAsync(sessionItem => sessionItem.Id == sessionItemId);
        var state = await dbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(schedulingState => schedulingState.RetrievalItemId == retrievalItemId);
        Assert.Null(item.Answer);
        Assert.Null(item.EvaluationJson);
        Assert.Empty(await dbContext.ReviewLogs.ToArrayAsync());
        Assert.Equal(SchedulingCardState.New, state.ToSchedulingState().State);
        Assert.Null(state.LastReview);
        Assert.Contains(retrievalItemId, itemIds);
    }

    [PostgresFact]
    public async Task GroundedFollowUpIsRenderedAndMustBeAnsweredBeforeConfirmation()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false, followUpEvidence: SourceText);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        await SeedItemsAsync(factory, "owner", count: 1);
        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = started.RootElement.GetProperty("currentItem").GetProperty("sessionItemId").GetGuid();

        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "Initial answer");
        using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(
            $"How does this approved evidence relate to your answer: “{SourceText}”?",
            body.RootElement.GetProperty("currentItem").GetProperty("evaluation").GetProperty("followUpQuestion").GetString());
        using var prematureConfirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        Assert.Equal(HttpStatusCode.Conflict, prematureConfirmation.StatusCode);

        using var followUp = await owner.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer = "Follow-up answer", isFollowUp = true }));
        Assert.Equal(HttpStatusCode.OK, followUp.StatusCode);
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Hard");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
    }

    [PostgresFact]
    public async Task UngroundedFollowUpReturnsFailureWithoutSavingAnswerOrSchedule()
    {
        await using var factory = new ReviewApiFactory(
            useUnavailableEvaluator: false,
            followUpEvidence: "Why are neural networks conscious?");
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        var itemIds = await SeedItemsAsync(factory, "owner", count: 1);
        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = started.RootElement.GetProperty("currentItem").GetProperty("sessionItemId").GetGuid();

        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "Initial answer");
        Assert.Equal(HttpStatusCode.BadGateway, answer.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var item = await dbContext.ReviewSessionItems.SingleAsync(item => item.Id == sessionItemId);
        var state = await dbContext.RetrievalItemSchedulingStates.AsNoTracking()
            .SingleAsync(state => state.RetrievalItemId == itemIds[0]);
        Assert.Null(item.Answer);
        Assert.Null(item.EvaluationJson);
        Assert.Null(state.LastReview);
        Assert.Empty(await dbContext.ReviewLogs.ToArrayAsync());
    }

    [PostgresFact]
    public async Task LegacyFollowUpIsHiddenAndDoesNotBlockRatingConfirmation()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        await SeedItemsAsync(factory, "owner", count: 1);
        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = started.RootElement.GetProperty("currentItem").GetProperty("sessionItemId").GetGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var item = await dbContext.ReviewSessionItems.SingleAsync(item => item.Id == sessionItemId);
            item.SetEvaluation(
                "Initial answer",
                null,
                $$"""{"contractVersion":"1.0","correctness":"Correct","omissions":[],"misconceptions":[],"evidenceUsed":["{{SourceText}}"],"feedback":"{{SourceText}}","suggestedRating":"Good","confidence":0.8,"followUpQuestion":"Why are networks conscious?","followUpPurposeful":true}""");
            await dbContext.SaveChangesAsync();
        }

        using var resumed = await owner.GetAsync($"/api/v1/review-sessions/{sessionId}");
        using var body = JsonDocument.Parse(await resumed.Content.ReadAsStringAsync());
        var evaluation = body.RootElement.GetProperty("currentItem").GetProperty("evaluation");
        Assert.Null(evaluation.GetProperty("followUpQuestion").GetString());
        Assert.False(evaluation.GetProperty("followUpPurposeful").GetBoolean());
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Hard");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
    }

    private static async Task<Guid[]> SeedItemsAsync(ReviewApiFactory factory, string userId, int count)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var createdAt = DateTimeOffset.UtcNow.AddDays(-2);
        var source = new LearningSource(userId, SourceText);
        var concept = new KnowledgeConcept(
            userId,
            source.Id,
            "Neural network",
            "A neural network learns patterns.",
            null,
            SourceText,
            1,
            [],
            createdAt);
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, createdAt);
        var retrievalItems = Enumerable.Range(0, count)
            .Select(index => new RetrievalItem(
                userId,
                source.Id,
                $"Question {index}?",
                RetrievalExerciseType.Recall,
                "A reference answer.",
                "Award credit for explaining how it learns patterns.",
                new string('a', 64),
                index,
                [new RetrievalItemConcept(concept.Id, SourceText)],
                createdAt))
            .ToArray();
        dbContext.Add(source);
        dbContext.Add(concept);
        dbContext.AddRange(retrievalItems);
        dbContext.AddRange(retrievalItems.Select(item => RetrievalItemSchedulingStateRecord.From(
            item.Id,
            new FsrsSchedulingEngine().Initialize(item.Id, createdAt))));
        await dbContext.SaveChangesAsync();
        return retrievalItems.Select(item => item.Id).ToArray();
    }

    private static Task<HttpResponseMessage> ConfirmAsync(
        HttpClient client,
        Guid sessionId,
        Guid sessionItemId,
        string rating) =>
        client.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/confirm",
            JsonContent(new { sessionItemId, rating }));

    private static Task<HttpResponseMessage> SubmitAsync(
        HttpClient client,
        Guid sessionId,
        Guid sessionItemId,
        string answer) =>
        client.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer, isFollowUp = false }));

    private static StringContent JsonContent<T>(T value) =>
        new(JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8, "application/json");

    private sealed class ReviewApiFactory(bool useUnavailableEvaluator, string? followUpEvidence = null) :
        WebApplicationFactory<Program>,
        IAsyncDisposable
    {
        private const string Issuer = "https://review.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly string _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        private string? _schema;
        private string? _testConnectionString;

        public async Task<HttpClient> CreateDatabaseClientAsync()
        {
            _schema = $"review_tests_{Guid.NewGuid():N}";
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
            if (!useUnavailableEvaluator)
            {
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IAnswerEvaluator>();
                    services.AddSingleton<IAnswerEvaluator>(new FakeAnswerEvaluator(followUpEvidence));
                });
            }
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

    private sealed class FakeAnswerEvaluator(string? followUpEvidence) : IAnswerEvaluator
    {
        public Task<AnswerEvaluationResult> EvaluateAsync(
            AnswerEvaluationInput input,
            CancellationToken cancellationToken) =>
            Task.FromResult(new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                AnswerCorrectness.Correct,
                [],
                [],
                [SourceText],
                SourceText,
                SchedulingRating.Good,
                0.9,
                input.FollowUpAnswer is null ? followUpEvidence : null,
                input.FollowUpAnswer is null && followUpEvidence is not null));
    }
}
