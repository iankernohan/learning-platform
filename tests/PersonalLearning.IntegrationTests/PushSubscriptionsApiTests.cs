using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class PushSubscriptionsApiTests
{
    private static readonly string ValidVapidPublicKey = ToBase64Url(Enumerable.Range(1, 65).Select(i => (byte)i).ToArray());
    private static readonly string ValidVapidPrivateKey = ToBase64Url(Enumerable.Range(100, 32).Select(i => (byte)i).ToArray());
    private static readonly string ValidP256dh = ToBase64Url(Enumerable.Range(10, 65).Select(i => (byte)i).ToArray());
    private static readonly string UpdatedP256dh = ToBase64Url(Enumerable.Range(20, 65).Select(i => (byte)i).ToArray());
    private static readonly string ValidAuth = ToBase64Url(Enumerable.Range(30, 16).Select(i => (byte)i).ToArray());
    private static readonly string UpdatedAuth = ToBase64Url(Enumerable.Range(40, 16).Select(i => (byte)i).ToArray());

    [Fact]
    public async Task EndpointsRequireAuthenticationAndConfigFailsClosedWithoutLeakingPrivateKey()
    {
        await using var disabledFactory = new PushApiFactory(webPushEnabled: false);
        using var disabledClient = disabledFactory.CreateClient();

        using var unauthConfig = await disabledClient.GetAsync("/api/v1/push-subscriptions/config");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthConfig.StatusCode);

        using var unauthList = await disabledClient.GetAsync("/api/v1/push-subscriptions");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthList.StatusCode);

        using var disabledConfigReq = CreateAuthedRequest(HttpMethod.Get, "/api/v1/push-subscriptions/config", disabledFactory.CreateToken("user-1"));
        using var disabledConfigResp = await disabledClient.SendAsync(disabledConfigReq);
        Assert.Equal(HttpStatusCode.OK, disabledConfigResp.StatusCode);
        using (var doc = JsonDocument.Parse(await disabledConfigResp.Content.ReadAsStringAsync()))
        {
            Assert.False(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("vapidPublicKey").ValueKind);
        }

        await using var enabledFactory = new PushApiFactory(
            webPushEnabled: true,
            vapidSubject: "mailto:alerts@example.com",
            vapidPublicKey: ValidVapidPublicKey,
            vapidPrivateKey: ValidVapidPrivateKey);
        using var enabledClient = enabledFactory.CreateClient();

        using var enabledConfigReq = CreateAuthedRequest(HttpMethod.Get, "/api/v1/push-subscriptions/config", enabledFactory.CreateToken("user-1"));
        using var enabledConfigResp = await enabledClient.SendAsync(enabledConfigReq);
        var enabledJson = await enabledConfigResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, enabledConfigResp.StatusCode);
        Assert.DoesNotContain(ValidVapidPrivateKey, enabledJson);
        using (var doc = JsonDocument.Parse(enabledJson))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.Equal(ValidVapidPublicKey, doc.RootElement.GetProperty("vapidPublicKey").GetString());
        }
    }

    [Fact]
    public async Task EnabledWebPushWithIncompleteConfigFailsClosedAtStartup()
    {
        await using var invalidFactory = new PushApiFactory(
            webPushEnabled: true,
            vapidSubject: "mailto:alerts@example.com",
            vapidPublicKey: ValidVapidPublicKey,
            vapidPrivateKey: null);

        Assert.Throws<InvalidOperationException>(() => invalidFactory.CreateClient());
    }

    [PostgresFact]
    public async Task PushSubscriptionLifecycleEnforcesValidationIdempotencyCapSanitizationAndOwnership()
    {
        await using var factory = new PushApiFactory(webPushEnabled: false);
        using var client = await factory.CreateDatabaseClientAsync();

        var userAToken = factory.CreateToken("push-user-a");
        var userBToken = factory.CreateToken("push-user-b");

        // Reject HTTP and SSRF endpoints.
        foreach (var badEndpoint in new[]
                 {
                     "http://fcm.googleapis.com/fcm/send/insecure",
                     "https://localhost/push",
                     "https://127.0.0.1/push",
                     "https://169.254.169.254/latest/meta-data/"
                 })
        {
            using var badReq = CreateAuthedJsonRequest(
                HttpMethod.Put,
                "/api/v1/push-subscriptions",
                userAToken,
                new { endpoint = badEndpoint, p256dh = ValidP256dh, auth = ValidAuth, deviceLabel = "Test" });
            using var badResp = await client.SendAsync(badReq);
            Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
        }

        // Upsert first subscription.
        const string endpointA = "https://web.push.apple.com/secret-token-path-abc123";
        using var createReq = CreateAuthedJsonRequest(
            HttpMethod.Put,
            "/api/v1/push-subscriptions",
            userAToken,
            new { endpoint = endpointA, p256dh = ValidP256dh, auth = ValidAuth, deviceLabel = "iPhone 16" });
        using var createResp = await client.SendAsync(createReq);
        var createJson = await createResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        Assert.DoesNotContain(ValidP256dh, createJson);
        Assert.DoesNotContain(ValidAuth, createJson);
        Assert.DoesNotContain("secret-token-path-abc123", createJson);

        Guid createdId;
        using (var doc = JsonDocument.Parse(createJson))
        {
            createdId = doc.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("web.push.apple.com", doc.RootElement.GetProperty("endpointHost").GetString());
            Assert.Equal("iPhone 16", doc.RootElement.GetProperty("deviceLabel").GetString());
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("lastUsedAt").ValueKind);
        }

        // Idempotent upsert on same (user, endpoint) preserves ID and updates label/keys.
        using var upsertReq = CreateAuthedJsonRequest(
            HttpMethod.Put,
            "/api/v1/push-subscriptions",
            userAToken,
            new { endpoint = endpointA, p256dh = UpdatedP256dh, auth = UpdatedAuth, deviceLabel = "iPhone 16 Pro" });
        using var upsertResp = await client.SendAsync(upsertReq);
        Assert.Equal(HttpStatusCode.OK, upsertResp.StatusCode);
        using (var doc = JsonDocument.Parse(await upsertResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal(createdId, doc.RootElement.GetProperty("id").GetGuid());
            Assert.Equal("iPhone 16 Pro", doc.RootElement.GetProperty("deviceLabel").GetString());
        }

        // List for User A returns sanitized metadata only.
        using var listAReq = CreateAuthedRequest(HttpMethod.Get, "/api/v1/push-subscriptions", userAToken);
        using var listAResp = await client.SendAsync(listAReq);
        var listAJson = await listAResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, listAResp.StatusCode);
        Assert.DoesNotContain(UpdatedP256dh, listAJson);
        Assert.DoesNotContain(UpdatedAuth, listAJson);
        Assert.DoesNotContain("secret-token-path-abc123", listAJson);
        using (var doc = JsonDocument.Parse(listAJson))
        {
            var items = doc.RootElement.GetProperty("items");
            Assert.Equal(1, items.GetArrayLength());
            Assert.Equal(createdId, items[0].GetProperty("id").GetGuid());
        }

        // Cross-user isolation: User B sees empty list and gets 404 when trying to delete User A's subscription.
        using var listBReq = CreateAuthedRequest(HttpMethod.Get, "/api/v1/push-subscriptions", userBToken);
        using var listBResp = await client.SendAsync(listBReq);
        Assert.Equal(HttpStatusCode.OK, listBResp.StatusCode);
        using (var doc = JsonDocument.Parse(await listBResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal(0, doc.RootElement.GetProperty("items").GetArrayLength());
        }

        using var crossDeleteReq = CreateAuthedRequest(HttpMethod.Delete, $"/api/v1/push-subscriptions/{createdId}", userBToken);
        using var crossDeleteResp = await client.SendAsync(crossDeleteReq);
        Assert.Equal(HttpStatusCode.NotFound, crossDeleteResp.StatusCode);

        // Enforce per-user cap (10 total; 1 already exists so add 9 more).
        for (var i = 1; i < PushSubscriptionService.MaxSubscriptionsPerUser; i++)
        {
            using var addReq = CreateAuthedJsonRequest(
                HttpMethod.Put,
                "/api/v1/push-subscriptions",
                userAToken,
                new
                {
                    endpoint = $"https://fcm.googleapis.com/fcm/send/device-{i}",
                    p256dh = ValidP256dh,
                    auth = ValidAuth,
                    deviceLabel = $"Device {i}"
                });
            using var addResp = await client.SendAsync(addReq);
            Assert.Equal(HttpStatusCode.OK, addResp.StatusCode);
        }

        using var overflowReq = CreateAuthedJsonRequest(
            HttpMethod.Put,
            "/api/v1/push-subscriptions",
            userAToken,
            new
            {
                endpoint = "https://fcm.googleapis.com/fcm/send/device-overflow",
                p256dh = ValidP256dh,
                auth = ValidAuth,
                deviceLabel = "Overflow"
            });
        using var overflowResp = await client.SendAsync(overflowReq);
        Assert.Equal(HttpStatusCode.Conflict, overflowResp.StatusCode);

        // Owner delete returns 204, repeating returns 404.
        using var deleteReq = CreateAuthedRequest(HttpMethod.Delete, $"/api/v1/push-subscriptions/{createdId}", userAToken);
        using var deleteResp = await client.SendAsync(deleteReq);
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        using var repeatDeleteReq = CreateAuthedRequest(HttpMethod.Delete, $"/api/v1/push-subscriptions/{createdId}", userAToken);
        using var repeatDeleteResp = await client.SendAsync(repeatDeleteReq);
        Assert.Equal(HttpStatusCode.NotFound, repeatDeleteResp.StatusCode);
    }

    [PostgresFact]
    public async Task ReviewPreferencesRoundTripsPushRemindersEnabledWithExistingEmailFields()
    {
        await using var factory = new PushApiFactory(webPushEnabled: false);
        using var client = await factory.CreateDatabaseClientAsync();
        var token = factory.CreateToken("prefs-push-user");

        // Default GET returns pushRemindersEnabled: false.
        using var getDefaultReq = CreateAuthedRequest(HttpMethod.Get, "/api/v1/review-preferences", token);
        using var getDefaultResp = await client.SendAsync(getDefaultReq);
        Assert.Equal(HttpStatusCode.OK, getDefaultResp.StatusCode);
        using (var doc = JsonDocument.Parse(await getDefaultResp.Content.ReadAsStringAsync()))
        {
            Assert.False(doc.RootElement.GetProperty("pushRemindersEnabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("emailRemindersEnabled").GetBoolean());
        }

        // PUT with pushRemindersEnabled: true alongside email fields.
        using var putReq = CreateAuthedJsonRequest(
            HttpMethod.Put,
            "/api/v1/review-preferences",
            token,
            new
            {
                targetDurationMinutes = 15,
                maximumDueItemsPerSession = 25,
                maximumNewItemsPerUtcDay = 6,
                desiredRetention = 0.88,
                emailRemindersEnabled = true,
                reminderEmail = "learner@example.test",
                reminderTimeZone = "UTC",
                reminderHourLocal = 8,
                pushRemindersEnabled = true
            });
        using var putResp = await client.SendAsync(putReq);
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
        using (var doc = JsonDocument.Parse(await putResp.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("pushRemindersEnabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("emailRemindersEnabled").GetBoolean());
            Assert.Equal("learner@example.test", doc.RootElement.GetProperty("reminderEmail").GetString());
            Assert.Equal(8, doc.RootElement.GetProperty("reminderHourLocal").GetInt32());
        }

        // Subsequent GET returns persisted pushRemindersEnabled: true.
        using var getPersistedReq = CreateAuthedRequest(HttpMethod.Get, "/api/v1/review-preferences", token);
        using var getPersistedResp = await client.SendAsync(getPersistedReq);
        Assert.Equal(HttpStatusCode.OK, getPersistedResp.StatusCode);
        using (var doc = JsonDocument.Parse(await getPersistedResp.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("pushRemindersEnabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("emailRemindersEnabled").GetBoolean());
        }
    }

    private static HttpRequestMessage CreateAuthedRequest(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static HttpRequestMessage CreateAuthedJsonRequest(HttpMethod method, string path, string token, object payload)
    {
        var request = CreateAuthedRequest(method, path, token);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        return request;
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private sealed class PushApiFactory(
        bool webPushEnabled,
        string? vapidSubject = null,
        string? vapidPublicKey = null,
        string? vapidPrivateKey = null) : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private const string Issuer = "https://push.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly string? _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning");
        private string? _schema;
        private string? _testConnectionString;

        public async Task<HttpClient> CreateDatabaseClientAsync()
        {
            _schema = $"push_tests_{Guid.NewGuid():N}";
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
            builder.UseSetting("WebPush:Enabled", webPushEnabled.ToString());
            if (webPushEnabled)
            {
                builder.UseSetting("ReviewReminders:ReviewAppUrl", "https://app.example.test/?view=review");
            }
            if (vapidSubject is not null)
            {
                builder.UseSetting("WebPush:Subject", vapidSubject);
            }

            if (vapidPublicKey is not null)
            {
                builder.UseSetting("WebPush:PublicKey", vapidPublicKey);
            }

            if (vapidPrivateKey is not null)
            {
                builder.UseSetting("WebPush:PrivateKey", vapidPrivateKey);
            }

            if (_testConnectionString is not null)
            {
                builder.UseSetting("ConnectionStrings:PersonalLearning", _testConnectionString);
            }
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
}
