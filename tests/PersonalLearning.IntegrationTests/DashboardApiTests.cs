using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;
using PersonalLearning.Infrastructure.Persistence;
using PersonalLearning.Infrastructure.Scheduling;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class DashboardApiTests
{
    private const string SourceText = "SECRET-SOURCE-TEXT a neural network learns patterns.";
    private const string AnswerText = "SECRET-ANSWER-TEXT";

    [PostgresFact]
    public async Task ProgressRequiresAuthentication()
    {
        await using var factory = new DashboardApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();

        using var response = await client.GetAsync("/api/v1/dashboard/progress");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task EmptyAccountReturnsZeroesAndNullAccuracy()
    {
        await using var factory = new DashboardApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var response = await client.GetAsync("/api/v1/dashboard/progress");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = body.RootElement;
        Assert.Equal(0, root.GetProperty("counts").GetProperty("sources").GetInt32());
        Assert.Equal(0, root.GetProperty("counts").GetProperty("concepts").GetProperty("total").GetInt32());
        Assert.Equal(0, root.GetProperty("counts").GetProperty("due").GetProperty("due").GetInt32());
        Assert.Equal(4, root.GetProperty("weeklyAccuracy").GetArrayLength());
        Assert.All(root.GetProperty("weeklyAccuracy").EnumerateArray(), week =>
            Assert.Equal(JsonValueKind.Null, week.GetProperty("accuracy").ValueKind));
        Assert.Equal(0, root.GetProperty("missedConcepts").GetArrayLength());
        var upcoming = root.GetProperty("upcomingSchedule");
        Assert.Equal(JsonValueKind.Null, upcoming.GetProperty("nextDueAt").ValueKind);
        Assert.Equal(0, upcoming.GetProperty("dueWithin24HoursCount").GetInt32());
        Assert.Equal(0, upcoming.GetProperty("dueWithin7DaysCount").GetInt32());
        Assert.Equal(0, upcoming.GetProperty("dueWithin30DaysCount").GetInt32());
        Assert.Equal(7, upcoming.GetProperty("dailyForecast").GetArrayLength());
    }

    [PostgresFact]
    public async Task ProgressAggregatesOwnerDataOnlyAndOmitsLearningContent()
    {
        var now = DateTimeOffset.UtcNow;
        await using var factory = new DashboardApiFactory(new FixedTimeProvider(now));
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        var startOfDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var weekStart = startOfDay.AddDays(-(((int)startOfDay.DayOfWeek + 6) % 7));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var source = new LearningSource("owner", SourceText);
            db.Add(new LearningSource("owner", "second"));
            db.Add(source);
            var accepted = Concept("owner", source.Id, "Zeta", KnowledgeReviewStatus.Accepted);
            var alpha = Concept("owner", source.Id, "Alpha", KnowledgeReviewStatus.NeedsReview);
            var rejected = Concept("owner", source.Id, "Rejected", KnowledgeReviewStatus.Rejected);
            db.AddRange(accepted, alpha, rejected);

            var overdue = Item("owner", source.Id, accepted.Id, 0, true, startOfDay.AddSeconds(-1), now, reviewed: true);
            var dueToday = Item("owner", source.Id, accepted.Id, 1, true, startOfDay.AddMinutes(1), now, reviewed: true);
            var future = Item("owner", source.Id, alpha.Id, 2, true, now.AddMinutes(5), now, reviewed: true);
            var inactive = Item("owner", source.Id, alpha.Id, 3, false, startOfDay.AddDays(-3), now, reviewed: true);
            db.AddRange(overdue.Item, dueToday.Item, future.Item, inactive.Item);
            db.AddRange(overdue.State, dueToday.State, future.State, inactive.State);

            var otherSource = new LearningSource("other", "other source");
            var otherConcept = Concept("other", otherSource.Id, "Other", KnowledgeReviewStatus.Accepted);
            var otherItem = Item("other", otherSource.Id, otherConcept.Id, 0, true, startOfDay.AddDays(-5), now, reviewed: true);
            db.AddRange(otherSource, otherConcept, otherItem.Item, otherItem.State);
            await db.SaveChangesAsync();

            await AddLogAsync(db, "owner", overdue.Item.Id, weekStart, "Again", "Correct");
            await AddLogAsync(db, "owner", overdue.Item.Id, now.AddDays(-31), "Again", "Correct");
            await AddLogAsync(db, "owner", dueToday.Item.Id, weekStart, "Again", "Incorrect");
            await AddLogAsync(db, "owner", future.Item.Id, weekStart, "Good", "PartiallyCorrect");
            await AddLogAsync(db, "owner", future.Item.Id, weekStart.AddDays(-7).AddHours(1), "Hard", "Correct");
            await AddLogAsync(db, "owner", future.Item.Id, weekStart.AddDays(-22).AddHours(1), "Again", "Correct");
            await AddLogAsync(db, "other", otherItem.Item.Id, now.AddMinutes(-1), "Again", "Correct");
            await AddLogAsync(db, "other", otherItem.Item.Id, now.AddMinutes(-2), "Again", "Correct");
        }

        using var response = await client.GetAsync("/api/v1/dashboard/progress");
        var json = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("SECRET", json);
        var counts = body.RootElement.GetProperty("counts");
        Assert.Equal(2, counts.GetProperty("sources").GetInt32());
        Assert.Equal(2, counts.GetProperty("concepts").GetProperty("total").GetInt32());
        Assert.Equal(1, counts.GetProperty("concepts").GetProperty("accepted").GetInt32());
        Assert.Equal(1, counts.GetProperty("concepts").GetProperty("needsReview").GetInt32());
        Assert.Equal(3, counts.GetProperty("activeRetrievalItems").GetInt32());
        Assert.Equal(2, counts.GetProperty("due").GetProperty("due").GetInt32());
        Assert.Equal(1, counts.GetProperty("due").GetProperty("overdue").GetInt32());

        var weeks = body.RootElement.GetProperty("weeklyAccuracy").EnumerateArray().ToArray();
        Assert.Equal(4, weeks.Length);
        Assert.Equal(weekStart.ToString("yyyy-MM-dd"), weeks[3].GetProperty("weekStart").GetString());
        Assert.Equal(0, weeks[0].GetProperty("reviewedCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, weeks[0].GetProperty("accuracy").ValueKind);
        Assert.Equal(1, weeks[2].GetProperty("reviewedCount").GetInt32());
        Assert.Equal(1.0, weeks[2].GetProperty("accuracy").GetDouble());
        // Accuracy is evaluator correctness only; confirmed Again ratings do not change it.
        var current = weeks[3];
        Assert.Equal(
            current.GetProperty("evaluatedCount").GetInt32(),
            current.GetProperty("reviewedCount").GetInt32());
        Assert.Equal(
            (double)current.GetProperty("correctCount").GetInt32() / current.GetProperty("evaluatedCount").GetInt32(),
            current.GetProperty("accuracy").GetDouble());

        var missed = body.RootElement.GetProperty("missedConcepts").EnumerateArray().ToArray();
        Assert.Equal(2, missed.Length);
        Assert.Equal("Zeta", missed[0].GetProperty("name").GetString());
        Assert.Equal(2, missed[0].GetProperty("againCount").GetInt32());
        Assert.Equal("Alpha", missed[1].GetProperty("name").GetString());
        Assert.Equal(1, missed[1].GetProperty("againCount").GetInt32());
    }

    [PostgresFact]
    public async Task DueCountsExcludeNewItemsFromOverdueAndExcludeFutureItemsFromDue()
    {
        var utcNow = DateTimeOffset.UtcNow;
        var now = utcNow.AddTicks(-(utcNow.Ticks % 10));
        var startOfDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        await using var factory = new DashboardApiFactory(new FixedTimeProvider(now));
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var source = new LearningSource("owner", SourceText);
            var concept = Concept("owner", source.Id, "Spacing", KnowledgeReviewStatus.Accepted);
            db.AddRange(source, concept);

            var overdueReview = Item("owner", source.Id, concept.Id, 0, true, startOfDay.AddMinutes(-1), now, reviewed: true);
            var oldNewPastStartOfDay = Item("owner", source.Id, concept.Id, 1, true, startOfDay.AddDays(-2), now, reviewed: false);
            var freshNew24hDelay = Item("owner", source.Id, concept.Id, 2, true, now.AddHours(24), now, reviewed: false);
            var futureReview = Item("owner", source.Id, concept.Id, 3, true, now.AddDays(2), now, reviewed: true);
            var inactiveFuture = Item("owner", source.Id, concept.Id, 4, false, now.AddHours(1), now, reviewed: true);

            var otherSource = new LearningSource("other", "other source");
            var otherConcept = Concept("other", otherSource.Id, "Other", KnowledgeReviewStatus.Accepted);
            var otherFuture = Item("other", otherSource.Id, otherConcept.Id, 0, true, now.AddHours(2), now, reviewed: true);

            db.AddRange(
                overdueReview.Item, oldNewPastStartOfDay.Item, freshNew24hDelay.Item, futureReview.Item, inactiveFuture.Item,
                otherSource, otherConcept, otherFuture.Item);
            db.AddRange(
                overdueReview.State, oldNewPastStartOfDay.State, freshNew24hDelay.State, futureReview.State, inactiveFuture.State,
                otherFuture.State);
            await db.SaveChangesAsync();
        }

        using var response = await client.GetAsync("/api/v1/dashboard/progress");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var counts = body.RootElement.GetProperty("counts");
        Assert.Equal(4, counts.GetProperty("activeRetrievalItems").GetInt32());
        Assert.Equal(2, counts.GetProperty("due").GetProperty("due").GetInt32());
        Assert.Equal(1, counts.GetProperty("due").GetProperty("overdue").GetInt32());

        var upcoming = body.RootElement.GetProperty("upcomingSchedule");
        Assert.Equal(now.AddHours(24), upcoming.GetProperty("nextDueAt").GetDateTimeOffset());
        Assert.Equal(1, upcoming.GetProperty("dueWithin24HoursCount").GetInt32());
        Assert.Equal(2, upcoming.GetProperty("dueWithin7DaysCount").GetInt32());
        Assert.Equal(2, upcoming.GetProperty("dueWithin30DaysCount").GetInt32());
        Assert.Equal(7, upcoming.GetProperty("dailyForecast").GetArrayLength());
    }

    [PostgresFact]
    public async Task MissedConceptTiesAreOrderedByNameAndLimitedToFive()
    {
        await using var factory = new DashboardApiFactory();
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        var now = DateTimeOffset.UtcNow;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var source = new LearningSource("owner", SourceText);
            db.Add(source);
            var names = new[] { "F", "E", "D", "C", "B", "A" };
            var concepts = names.Select(name => Concept("owner", source.Id, name, KnowledgeReviewStatus.Accepted)).ToArray();
            db.AddRange(concepts);
            var items = concepts.Select((concept, index) =>
                Item("owner", source.Id, concept.Id, index, true, now.AddDays(1), now)).ToArray();
            db.AddRange(items.Select(item => item.Item));
            db.AddRange(items.Select(item => item.State));
            await db.SaveChangesAsync();
            foreach (var item in items)
            {
                await AddLogAsync(db, "owner", item.Item.Id, now.AddMinutes(-1), "Again", "Incorrect");
            }
        }

        using var response = await client.GetAsync("/api/v1/dashboard/progress");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(
            ["A", "B", "C", "D", "E"],
            body.RootElement.GetProperty("missedConcepts").EnumerateArray()
                .Select(concept => concept.GetProperty("name").GetString()));
    }

    private static KnowledgeConcept Concept(string userId, Guid sourceId, string name, KnowledgeReviewStatus status)
    {
        var concept = new KnowledgeConcept(userId, sourceId, name, "definition", null, SourceText, 1, [], DateTimeOffset.UtcNow);
        concept.SetReviewStatus(status, DateTimeOffset.UtcNow);
        return concept;
    }

    private static (RetrievalItem Item, RetrievalItemSchedulingStateRecord State) Item(
        string userId,
        Guid sourceId,
        Guid conceptId,
        int ordinal,
        bool active,
        DateTimeOffset due,
        DateTimeOffset now,
        bool reviewed = false)
    {
        var item = new RetrievalItem(
            userId,
            sourceId,
            $"Question {ordinal}?",
            RetrievalExerciseType.Recall,
            "reference",
            "rubric",
            new string('a', 64),
            ordinal,
            [new RetrievalItemConcept(conceptId, SourceText)],
            now.AddDays(-40));
        item.SetActive(active, now);
        var initial = new FsrsSchedulingEngine().Initialize(item.Id, now.AddDays(-40));
        var configured = reviewed
            ? initial with
            {
                State = SchedulingCardState.Review,
                Stability = 10.0,
                Difficulty = 5.0,
                Due = due,
                LastReview = due.AddDays(-5)
            }
            : initial with { Due = due };
        var state = RetrievalItemSchedulingStateRecord.From(item.Id, configured);
        return (item, state);
    }

    private static async Task AddLogAsync(
        LearningDbContext db,
        string userId,
        Guid retrievalItemId,
        DateTimeOffset reviewedAt,
        string confirmedRating,
        string correctness)
    {
        var session = new ReviewSession(userId, reviewedAt);
        var sessionItem = new ReviewSessionItem(
            session.Id, userId, retrievalItemId, 0, "Question?", RetrievalExerciseType.Recall, false);
        session.AddItem(sessionItem);
        db.Add(session);
        await db.SaveChangesAsync();
        db.Add(new ReviewLog(
            userId,
            sessionItem.Id,
            retrievalItemId,
            reviewedAt,
            "Question?",
            RetrievalExerciseType.Recall,
            AnswerText,
            null,
            $$"""{"contractVersion":"1.0","correctness":"{{correctness}}","feedback":"SECRET-FEEDBACK"}""",
            "Good",
            confirmedRating,
            "{}"));
        await db.SaveChangesAsync();
    }

    private sealed class DashboardApiFactory : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private const string Issuer = "https://dashboard.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly TimeProvider _timeProvider;
        private readonly string _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        private string? _schema;
        private string? _testConnectionString;

        public DashboardApiFactory(TimeProvider? timeProvider = null)
        {
            _timeProvider = timeProvider ?? TimeProvider.System;
        }

        public async Task<HttpClient> CreateDatabaseClientAsync()
        {
            _schema = $"dashboard_tests_{Guid.NewGuid():N}";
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
            await scope.ServiceProvider.GetRequiredService<LearningDbContext>().Database.MigrateAsync();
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
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(_timeProvider);
            });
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

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
