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
using PersonalLearning.Api.Notifications;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class ReviewRemindersApiTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 12, 6, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DispatchRejectsMissingInvalidUnconfiguredSecretAndUserJwt()
    {
        await using var unconfiguredFactory = new ReminderApiFactory(dispatchSecret: null, useUnavailableSender: true);
        using var unconfiguredClient = unconfiguredFactory.CreateClient();
        using var unconfiguredResponse = await unconfiguredClient.PostAsync("/api/v1/internal/reminders/dispatch", null);
        Assert.Equal(HttpStatusCode.Unauthorized, unconfiguredResponse.StatusCode);

        await using var factory = new ReminderApiFactory(dispatchSecret: "super-secret-cron-token", useUnavailableSender: true);
        using var client = factory.CreateClient();

        using var missingSecret = await client.PostAsync("/api/v1/internal/reminders/dispatch", null);
        Assert.Equal(HttpStatusCode.Unauthorized, missingSecret.StatusCode);

        using var wrongSecretRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        wrongSecretRequest.Headers.Add(ReviewReminderEndpoints.DispatchSecretHeaderName, "wrong-secret");
        using var wrongSecret = await client.SendAsync(wrongSecretRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongSecret.StatusCode);

        using var userJwtRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        userJwtRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("user-1"));
        using var userJwtResponse = await client.SendAsync(userJwtRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, userJwtResponse.StatusCode);

        using var validRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        validRequest.Headers.Add(ReviewReminderEndpoints.DispatchSecretHeaderName, "super-secret-cron-token");
        using var unavailableResponse = await client.SendAsync(validRequest);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailableResponse.StatusCode);
    }

    [Fact]
    public async Task StartupFailsClosedWhenWebPushEnabledWithoutReviewAppUrl()
    {
        await using var factory = new ReminderApiFactory(
            dispatchSecret: "super-secret-cron-token",
            useUnavailableSender: true,
            enableWebPushWithoutReviewUrl: true);

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("ReviewReminders:ReviewAppUrl", exception.Message);
    }

    [PostgresFact]
    public async Task DispatchIsIdempotentSuppressesZeroDueAndOptedOutAndOmitsNotesFromPayload()
    {
        const string secret = "integration-dispatch-secret-12345";
        await using var factory = new ReminderApiFactory(dispatchSecret: secret, useUnavailableSender: false);
        using var client = await factory.CreateDatabaseClientAsync();

        var dueUser = "user-due";
        var zeroDueUser = "user-zero";
        var optedOutUser = "user-opted-out";

        await SetPreferencesAsync(client, factory, dueUser, enabled: true, "due@example.test", "UTC", 9);
        await SetPreferencesAsync(client, factory, zeroDueUser, enabled: true, "zero@example.test", "UTC", 9);
        await SetPreferencesAsync(client, factory, optedOutUser, enabled: false, "optedout@example.test", "UTC", 9);

        await SeedDueRetrievalItemAsync(
            factory.Services,
            dueUser,
            conceptName: "Spaced Repetition",
            secretNoteText: "RAW_SECRET_NOTE_SHOULD_NEVER_APPEAR",
            secretAnswerText: "RAW_SECRET_ANSWER_SHOULD_NEVER_APPEAR");
        await SeedDueRetrievalItemAsync(
            factory.Services,
            optedOutUser,
            conceptName: "Opted Out Topic",
            secretNoteText: "OPTED_OUT_NOTE",
            secretAnswerText: "OPTED_OUT_ANSWER");

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        firstRequest.Headers.Add(ReviewReminderEndpoints.DispatchSecretHeaderName, secret);
        using var firstResponse = await client.SendAsync(firstRequest);
        var firstJson = await firstResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        using (var doc = JsonDocument.Parse(firstJson))
        {
            Assert.Equal(2, doc.RootElement.GetProperty("optedInUsersChecked").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("sentCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("skippedZeroDueCount").GetInt32());
            Assert.Equal(0, doc.RootElement.GetProperty("skippedAlreadyDispatchedCount").GetInt32());
        }

        Assert.DoesNotContain("due@example.test", firstJson);
        Assert.DoesNotContain("Spaced Repetition", firstJson);
        Assert.DoesNotContain("RAW_SECRET_NOTE_SHOULD_NEVER_APPEAR", firstJson);

        var sentMessage = Assert.Single(factory.FakeSender.SentMessages);
        Assert.Equal("due@example.test", sentMessage.RecipientEmail);
        Assert.Equal(1, sentMessage.TotalDueCount);
        var topic = Assert.Single(sentMessage.TopTopics);
        Assert.Equal("Spaced Repetition", topic.ConceptName);
        var formatted = ReviewReminderEmailFormatter.Format(sentMessage);
        Assert.DoesNotContain("RAW_SECRET_NOTE_SHOULD_NEVER_APPEAR", formatted.PlainTextBody);
        Assert.DoesNotContain("RAW_SECRET_ANSWER_SHOULD_NEVER_APPEAR", formatted.PlainTextBody);

        // Second invocation on the same day must be strictly idempotent.
        using var secondRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        secondRequest.Headers.Add(ReviewReminderEndpoints.DispatchSecretHeaderName, secret);
        using var secondResponse = await client.SendAsync(secondRequest);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        using (var doc = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal(0, doc.RootElement.GetProperty("sentCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("skippedAlreadyDispatchedCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("skippedZeroDueCount").GetInt32());
        }

        Assert.Single(factory.FakeSender.SentMessages);
    }

    [PostgresFact]
    public async Task DispatchesWebPushIndependentlyPrunesGoneSubscriptionsAndUpdatesLastUsedAt()
    {
        const string secret = "integration-push-dispatch-secret-12345";
        await using var factory = new ReminderApiFactory(
            dispatchSecret: secret,
            useUnavailableSender: true,
            useFakePushSender: true);
        using var client = await factory.CreateDatabaseClientAsync();

        var pushUser = "user-push-due";
        var zeroUser = "user-push-zero";

        await SetPreferencesAsync(
            client,
            factory,
            pushUser,
            enabled: false,
            email: null,
            timeZone: "UTC",
            hourLocal: 9,
            pushRemindersEnabled: true);
        await SetPreferencesAsync(
            client,
            factory,
            zeroUser,
            enabled: false,
            email: null,
            timeZone: "UTC",
            hourLocal: 9,
            pushRemindersEnabled: true);

        await SeedDueRetrievalItemAsync(
            factory.Services,
            pushUser,
            conceptName: "Spaced Repetition",
            secretNoteText: "RAW_PUSH_SECRET_NOTE",
            secretAnswerText: "RAW_PUSH_SECRET_ANSWER");

        var okSubId = await SeedPushSubscriptionAsync(factory.Services, pushUser, "https://web.push.apple.com/active-1");
        var goneSubId = await SeedPushSubscriptionAsync(factory.Services, pushUser, "https://web.push.apple.com/gone-1");
        factory.FakePushSender.ResultsByEndpoint["https://web.push.apple.com/gone-1"] =
            new WebPushDeliveryResult(WebPushDeliveryStatus.SubscriptionGone, 410);

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        firstRequest.Headers.Add(ReviewReminderEndpoints.DispatchSecretHeaderName, secret);
        using var firstResponse = await client.SendAsync(firstRequest);
        var firstJson = await firstResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        using (var doc = JsonDocument.Parse(firstJson))
        {
            Assert.Equal(2, doc.RootElement.GetProperty("optedInUsersChecked").GetInt32());
            Assert.Equal(0, doc.RootElement.GetProperty("sentCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("skippedZeroDueCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("pushSentCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("pushPrunedCount").GetInt32());
            Assert.Equal(0, doc.RootElement.GetProperty("pushFailedCount").GetInt32());
        }

        var sentPush = Assert.Single(factory.FakePushSender.SentPayloads);
        Assert.Equal(1, sentPush.Payload.DueCount);
        Assert.DoesNotContain("RAW_PUSH_SECRET_NOTE", sentPush.Payload.ToJson());
        Assert.DoesNotContain("RAW_PUSH_SECRET_ANSWER", sentPush.Payload.ToJson());
        Assert.DoesNotContain("Spaced Repetition", sentPush.Payload.ToJson());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var remaining = await dbContext.PushSubscriptions
                .AsNoTracking()
                .Where(s => s.UserId == pushUser)
                .ToListAsync();
            var surviving = Assert.Single(remaining);
            Assert.Equal(okSubId, surviving.Id);
            Assert.Equal(FixedUtcNow, surviving.LastUsedAt);
            Assert.DoesNotContain(remaining, s => s.Id == goneSubId);
        }

        // Repeat call on same day must be idempotent for push.
        using var secondRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/reminders/dispatch");
        secondRequest.Headers.Add(ReviewReminderEndpoints.DispatchSecretHeaderName, secret);
        using var secondResponse = await client.SendAsync(secondRequest);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        using (var doc = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal(0, doc.RootElement.GetProperty("pushSentCount").GetInt32());
            Assert.Equal(1, doc.RootElement.GetProperty("skippedAlreadyDispatchedCount").GetInt32());
        }

        Assert.Single(factory.FakePushSender.SentPayloads);
    }

    private static async Task<Guid> SeedPushSubscriptionAsync(
        IServiceProvider services,
        string userId,
        string endpoint)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var record = new PersonalLearning.Domain.Notifications.PushSubscriptionRecord(
            Guid.NewGuid(),
            userId,
            endpoint,
            "BEl62iUYgUivxIkv69yViEuiBIa-Ib9-SkvMeAtA3LFgDzkrxZJjSgSnfckjBJuBkr3qBUYIHBQFLXYp5Nksh8U",
            "tBHItJI5svbpez7KI4CCXg",
            "Integration Device",
            FixedUtcNow,
            FixedUtcNow);
        dbContext.PushSubscriptions.Add(record);
        await dbContext.SaveChangesAsync();
        return record.Id;
    }

    private static async Task SetPreferencesAsync(
        HttpClient client,
        ReminderApiFactory factory,
        string userId,
        bool enabled,
        string? email,
        string timeZone,
        int hourLocal,
        bool pushRemindersEnabled = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/review-preferences")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new
                {
                    targetDurationMinutes = 10,
                    maximumDueItemsPerSession = 20,
                    maximumNewItemsPerUtcDay = 5,
                    desiredRetention = 0.9,
                    emailRemindersEnabled = enabled,
                    reminderEmail = email,
                    reminderTimeZone = timeZone,
                    reminderHourLocal = hourLocal,
                    pushRemindersEnabled
                }),
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken(userId));
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task SeedDueRetrievalItemAsync(
        IServiceProvider services,
        string userId,
        string conceptName,
        string secretNoteText,
        string secretAnswerText)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();

        var now = FixedUtcNow.AddDays(-2);

        var source = new LearningSource(userId, secretNoteText, "Memory", "Spacing");
        var concept = new KnowledgeConcept(
            userId,
            source.Id,
            conceptName,
            "Definition",
            null,
            secretNoteText,
            0.95,
            [],
            now);
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, now);
        var item = new RetrievalItem(
            userId,
            source.Id,
            "Question prompt?",
            RetrievalExerciseType.Recall,
            secretAnswerText,
            "Rubric",
            new string('a', 64),
            0,
            [new RetrievalItemConcept(concept.Id, secretNoteText)],
            now);
        var initialState = new PersonalLearning.Infrastructure.Scheduling.FsrsSchedulingEngine()
            .Initialize(item.Id, now);
        var scheduling = RetrievalItemSchedulingStateRecord.From(item.Id, initialState);

        dbContext.AddRange(source, concept, item, scheduling);
        await dbContext.SaveChangesAsync();
    }

    private sealed class ReminderApiFactory(
        string? dispatchSecret,
        bool useUnavailableSender,
        bool useFakePushSender = false,
        bool enableWebPushWithoutReviewUrl = false) :
        WebApplicationFactory<Program>,
        IAsyncDisposable
    {
        private const string Issuer = "https://reminders.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly string? _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning");
        private string? _schema;
        private string? _testConnectionString;

        public FakeReminderSender FakeSender { get; } = new();

        public FakeWebPushSender FakePushSender { get; } = new();

        public async Task<HttpClient> CreateDatabaseClientAsync()
        {
            _schema = $"reminder_tests_{Guid.NewGuid():N}";
            await using (var connection = new NpgsqlConnection(_adminConnectionString!))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = $"CREATE SCHEMA \"{_schema}\"";
                await command.ExecuteNonQueryAsync();
            }

            _testConnectionString = new NpgsqlConnectionStringBuilder(_adminConnectionString!)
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
            if (_testConnectionString is not null)
            {
                builder.UseSetting("ConnectionStrings:PersonalLearning", _testConnectionString);
            }

            if (dispatchSecret is not null)
            {
                builder.UseSetting("ReviewReminders:DispatchSecret", dispatchSecret);
            }

            if (enableWebPushWithoutReviewUrl)
            {
                using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                var parameters = ecdsa.ExportParameters(true);
                var publicKey = new byte[65];
                publicKey[0] = 0x04;
                Buffer.BlockCopy(parameters.Q.X!, 0, publicKey, 1, 32);
                Buffer.BlockCopy(parameters.Q.Y!, 0, publicKey, 33, 32);

                builder.UseSetting("WebPush:Enabled", "true");
                builder.UseSetting("WebPush:Subject", "mailto:reminders@example.test");
                builder.UseSetting("WebPush:PublicKey", Base64UrlEncoder.Encode(publicKey));
                builder.UseSetting("WebPush:PrivateKey", Base64UrlEncoder.Encode(parameters.D!));
            }

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedUtcNow));
                services.RemoveAll<ReviewReminderDispatchOptions>();
                services.AddSingleton(new ReviewReminderDispatchOptions(new Uri("https://app.example.test/?view=review")));

                if (!useUnavailableSender)
                {
                    services.RemoveAll<IReviewReminderSender>();
                    services.AddSingleton<IReviewReminderSender>(FakeSender);
                }

                if (useFakePushSender)
                {
                    services.RemoveAll<IWebPushReminderSender>();
                    services.AddSingleton<IWebPushReminderSender>(FakePushSender);
                }
            });
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            if (_schema is null || _adminConnectionString is null)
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

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakeReminderSender : IReviewReminderSender
    {
        public List<ReviewReminderMessage> SentMessages { get; } = [];

        public Task SendAsync(ReviewReminderMessage message, CancellationToken cancellationToken)
        {
            SentMessages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWebPushSender : IWebPushReminderSender
    {
        public Dictionary<string, WebPushDeliveryResult> ResultsByEndpoint { get; } = [];

        public List<(PersonalLearning.Domain.Notifications.PushSubscriptionRecord Subscription, WebPushReminderPayload Payload)> SentPayloads { get; } = [];

        public Task<WebPushDeliveryResult> SendAsync(
            PersonalLearning.Domain.Notifications.PushSubscriptionRecord subscription,
            WebPushReminderPayload payload,
            CancellationToken cancellationToken)
        {
            if (ResultsByEndpoint.TryGetValue(subscription.Endpoint, out var configuredResult))
            {
                return Task.FromResult(configuredResult);
            }

            SentPayloads.Add((subscription, payload));
            return Task.FromResult(new WebPushDeliveryResult(WebPushDeliveryStatus.Sent, 201));
        }
    }
}
