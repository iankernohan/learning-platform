using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace PersonalLearning.IntegrationTests;

public sealed class OpenApiAndCorsTests
{
    private const string Issuer = "https://supabase.example.test/auth/v1";
    private const string Audience = "authenticated";

    [Fact]
    public async Task OpenApiDocumentIsServedInDevelopmentWithApiV1RoutesAndDtos()
    {
        using var factory = new ApiTestFactory(Environments.Development);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.True(root.TryGetProperty("openapi", out var version));
        Assert.StartsWith("3.", version.GetString(), StringComparison.Ordinal);

        var paths = root.GetProperty("paths");
        string[] expectedPaths =
        [
            "/api/v1/me",
            "/api/v1/sources",
            "/api/v1/sources/{sourceId}/process",
            "/api/v1/sources/{sourceId}/knowledge",
            "/api/v1/knowledge/concepts/{conceptId}",
            "/api/v1/knowledge/relationships/{relationshipId}",
            "/api/v1/sources/{sourceId}/retrieval-items",
            "/api/v1/retrieval-items/{itemId}",
            "/api/v1/review-sessions/daily",
            "/api/v1/review-sessions/{sessionId}",
            "/api/v1/review-sessions/{sessionId}/end",
            "/api/v1/review-sessions/{sessionId}/answers",
            "/api/v1/review-sessions/{sessionId}/confirm",
            "/api/v1/review-sessions/history",
            "/api/v1/review-preferences",
            "/api/v1/provider-consent",
            "/api/v1/dashboard/progress"
        ];
        foreach (var expectedPath in expectedPaths)
        {
            Assert.True(paths.TryGetProperty(expectedPath, out _), $"Expected OpenAPI path '{expectedPath}'.");
        }

        var schemas = root.GetProperty("components").GetProperty("schemas");
        string[] expectedSchemas =
        [
            "CurrentUserResponse",
            "CreateLearningSourceRequest",
            "LearningSourceResponse",
            "LearningSourceCollectionResponse",
            "KnowledgeGraphResponse",
            "RetrievalItemResponse",
            "ReviewSessionResponse",
            "ReviewHistoryResponse",
            "ReviewPreferencesResponse",
            "ProviderConsentResponse",
            "ProgressDashboardResponse"
        ];
        foreach (var expectedSchema in expectedSchemas)
        {
            Assert.True(schemas.TryGetProperty(expectedSchema, out _), $"Expected OpenAPI schema '{expectedSchema}'.");
        }

        Assert.DoesNotContain("LearningDbContext", body, StringComparison.Ordinal);
        Assert.DoesNotContain("RetrievalItemSchedulingStateRecord", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task OpenApiDocumentIsDisabledByDefaultInProduction(string? enabledSetting)
    {
        var settings = new Dictionary<string, string?>();
        if (enabledSetting is not null)
        {
            settings["OpenApi:Enabled"] = enabledSetting;
        }

        using var factory = new ApiTestFactory(Environments.Production, settings);
        using var client = factory.CreateClient();

        var anonymousResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.NotFound, anonymousResponse.StatusCode);

        using var authenticatedRequest = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        authenticatedRequest.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateToken("openapi-prod-user"));
        var authenticatedResponse = await client.SendAsync(authenticatedRequest);
        Assert.Equal(HttpStatusCode.NotFound, authenticatedResponse.StatusCode);
    }

    [Fact]
    public async Task OpenApiDocumentCanBeEnabledInProductionWhenExplicitlyOptedIn()
    {
        using var factory = new ApiTestFactory(
            Environments.Production,
            new Dictionary<string, string?>
            {
                ["OpenApi:Enabled"] = "true"
            });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.True(document.RootElement.GetProperty("paths").TryGetProperty("/api/v1/sources", out _));
    }

    [Fact]
    public async Task OpenApiDocumentCanBeDisabledInDevelopment()
    {
        using var factory = new ApiTestFactory(
            Environments.Development,
            new Dictionary<string, string?>
            {
                ["OpenApi:Enabled"] = "false"
            });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void InvalidOpenApiSettingFailsClosedAtStartup()
    {
        using var factory = new ApiTestFactory(
            Environments.Production,
            new Dictionary<string, string?>
            {
                ["OpenApi:Enabled"] = "not-a-bool"
            });

        Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task DefaultCorsDeniesCrossOriginRequests(string? allowedOrigins)
    {
        var settings = new Dictionary<string, string?>();
        if (allowedOrigins is not null)
        {
            settings["Cors:AllowedOrigins"] = allowedOrigins;
        }

        using var factory = new ApiTestFactory(Environments.Production, settings);
        using var client = factory.CreateClient();

        using var preflight = CreatePreflightRequest("/api/v1/sources", "https://app.example.test", "POST");
        var preflightResponse = await client.SendAsync(preflight);
        Assert.False(preflightResponse.Headers.Contains("Access-Control-Allow-Origin"));

        using var authenticatedGet = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        authenticatedGet.Headers.Add("Origin", "https://app.example.test");
        authenticatedGet.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("cors-user-1"));
        var getResponse = await client.SendAsync(authenticatedGet);

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.False(getResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("https://*.example.test")]
    [InlineData("not-a-uri")]
    [InlineData("ftp://files.example.test")]
    [InlineData("https://app.example.test/app")]
    [InlineData("https://app.example.test/")]
    [InlineData("https://app.example.test?query=1")]
    [InlineData("https://app.example.test#fragment")]
    [InlineData("https://user:pass@app.example.test")]
    [InlineData("https://app.example.test,")]
    [InlineData("https://app.example.test;;https://other.example.test")]
    [InlineData("   ")]
    [InlineData("http://app.example.test")]
    [InlineData("http://localhost:5173")]
    public void InvalidCorsOriginFailsClosedAtStartupInProduction(string rawOrigins)
    {
        using var factory = new ApiTestFactory(
            Environments.Production,
            new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins"] = rawOrigins
            });

        Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
    }

    [Fact]
    public void EmptyIndexedCorsOriginEntryFailsClosedAtStartup()
    {
        using var factory = new ApiTestFactory(
            Environments.Production,
            new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins:0"] = ""
            });

        Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
    }

    [Fact]
    public async Task AllowedCorsOriginsAllowMatchingOriginAndRejectUnapprovedOrigin()
    {
        const string allowedOrigin = "https://app.example.test";
        const string secondAllowedOrigin = "https://other.example.test:8443";
        const string unapprovedOrigin = "https://unapproved.example.test";

        using var factory = new ApiTestFactory(
            Environments.Production,
            new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins"] = $"{allowedOrigin}; {secondAllowedOrigin}"
            });
        using var client = factory.CreateClient();

        foreach (var method in new[] { "GET", "POST", "PATCH", "PUT", "DELETE" })
        {
            using var preflight = CreatePreflightRequest(
                "/api/v1/sources",
                allowedOrigin,
                method,
                "Authorization, Content-Type");
            var preflightResponse = await client.SendAsync(preflight);

            Assert.Equal(HttpStatusCode.NoContent, preflightResponse.StatusCode);
            Assert.Equal(
                allowedOrigin,
                Assert.Single(preflightResponse.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.False(preflightResponse.Headers.Contains("Access-Control-Allow-Credentials"));
        }

        using var secondOriginRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        secondOriginRequest.Headers.Add("Origin", secondAllowedOrigin);
        secondOriginRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("cors-user-2"));
        var secondOriginResponse = await client.SendAsync(secondOriginRequest);

        Assert.Equal(HttpStatusCode.OK, secondOriginResponse.StatusCode);
        Assert.Equal(
            secondAllowedOrigin,
            Assert.Single(secondOriginResponse.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(secondOriginResponse.Headers.Contains("Access-Control-Allow-Credentials"));

        using var unapprovedPreflight = CreatePreflightRequest("/api/v1/sources", unapprovedOrigin, "POST");
        var unapprovedPreflightResponse = await client.SendAsync(unapprovedPreflight);
        Assert.False(unapprovedPreflightResponse.Headers.Contains("Access-Control-Allow-Origin"));

        using var unapprovedGet = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        unapprovedGet.Headers.Add("Origin", unapprovedOrigin);
        unapprovedGet.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("cors-user-3"));
        var unapprovedGetResponse = await client.SendAsync(unapprovedGet);

        Assert.Equal(HttpStatusCode.OK, unapprovedGetResponse.StatusCode);
        Assert.False(unapprovedGetResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task IndexedCorsOriginsAndLocalDevelopmentOriginWorkWhenConfigured()
    {
        const string localOrigin = "http://localhost:5173";
        using var factory = new ApiTestFactory(
            Environments.Development,
            new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins:0"] = localOrigin
            });
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Add("Origin", localOrigin);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("dev-cors-user"));

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(localOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    private static HttpRequestMessage CreatePreflightRequest(
        string path,
        string origin,
        string method,
        string? requestHeaders = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        if (requestHeaders is not null)
        {
            request.Headers.Add("Access-Control-Request-Headers", requestHeaders);
        }

        return request;
    }

    private sealed class ApiTestFactory(
        string environmentName,
        IReadOnlyDictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
    {
        private const string KeyId = "openapi-cors-test-key";
        private readonly RSA _rsa = RSA.Create(2048);

        public string CreateToken(string subject)
        {
            var credentials = new SigningCredentials(
                new RsaSecurityKey(_rsa) { KeyId = KeyId },
                SecurityAlgorithms.RsaSha256);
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
            builder.UseEnvironment(environmentName);
            builder.UseSetting("Authentication:Issuer", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("ConnectionStrings:PersonalLearning", "Host=localhost;Database=learning_test;Username=test");

            if (settings is not null)
            {
                foreach (var pair in settings)
                {
                    builder.UseSetting(pair.Key, pair.Value);
                }
            }

            builder.ConfigureTestServices(services =>
            {
                services.Configure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options => options.Backchannel = new HttpClient(
                        new DiscoveryResponseHandler(_rsa.ExportParameters(false))));
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _rsa.Dispose();
            }
        }

        private sealed class DiscoveryResponseHandler(RSAParameters publicKey) : HttpMessageHandler
        {
            private const string JwksUri = $"{Issuer}/.well-known/jwks.json";

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var path = request.RequestUri?.AbsolutePath ?? string.Empty;
                var responseContent = path switch
                {
                    "/auth/v1/.well-known/openid-configuration" => JsonSerializer.Serialize(new
                    {
                        issuer = Issuer,
                        jwks_uri = JwksUri
                    }),
                    "/auth/v1/.well-known/jwks.json" => JsonSerializer.Serialize(new
                    {
                        keys = new[]
                        {
                            new
                            {
                                kty = "RSA",
                                use = "sig",
                                kid = KeyId,
                                alg = SecurityAlgorithms.RsaSha256,
                                n = Base64UrlEncoder.Encode(publicKey.Modulus!),
                                e = Base64UrlEncoder.Encode(publicKey.Exponent!)
                            }
                        }
                    }),
                    _ => null
                };

                return Task.FromResult(new HttpResponseMessage(
                    responseContent is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
                {
                    Content = new StringContent(responseContent ?? string.Empty)
                });
            }
        }
    }
}
