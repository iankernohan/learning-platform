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
using Microsoft.IdentityModel.Tokens;

namespace PersonalLearning.IntegrationTests;

public sealed class AuthenticationTests : IClassFixture<AuthenticationTests.ApiFactory>
{
    private const string Issuer = "https://supabase.example.test/auth/v1";
    private const string Audience = "authenticated";
    private readonly ApiFactory _factory;

    public AuthenticationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CurrentUserRequiresBearerToken()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CurrentUserReturnsOnlyValidatedSubject()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(subject: "user-123"));

        var response = await client.GetAsync("/api/v1/me");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Single(document.RootElement.EnumerateObject());
        Assert.Equal("user-123", document.RootElement.GetProperty("subject").GetString());
    }

    [Fact]
    public async Task CurrentUserRejectsMalformedToken()
    {
        await AssertUnauthorized("not-a-jwt");
    }

    [Fact]
    public async Task CurrentUserRejectsExpiredToken()
    {
        await AssertUnauthorized(CreateToken(expires: DateTime.UtcNow.AddMinutes(-5)));
    }

    [Fact]
    public async Task CurrentUserRejectsWrongIssuer()
    {
        await AssertUnauthorized(CreateToken(issuer: "https://other.example.test"));
    }

    [Fact]
    public async Task CurrentUserRejectsWrongAudience()
    {
        await AssertUnauthorized(CreateToken(audience: "other-audience"));
    }

    [Fact]
    public async Task CurrentUserRejectsInvalidSignature()
    {
        await AssertUnauthorized(CreateToken(signingKey: RandomNumberGenerator.GetBytes(32)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task CurrentUserRejectsMissingOrEmptySubject(string? subject)
    {
        await AssertUnauthorized(CreateToken(subject: subject));
    }

    [Fact]
    public async Task HealthEndpointIsPublic()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CurrentUserAcceptsAsymmetricTokenFromIssuerDiscovery()
    {
        using var factory = new AsymmetricApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken());

        var response = await client.GetAsync("/api/v1/me");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("asymmetric-user", document.RootElement.GetProperty("subject").GetString());
        Assert.Contains("/auth/v1/.well-known/openid-configuration", factory.MetadataRequests);
        Assert.Contains("/auth/v1/.well-known/jwks.json", factory.MetadataRequests);
    }

    private async Task AssertUnauthorized(string token)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private string CreateToken(
        string? subject = "user-123",
        string issuer = Issuer,
        string audience = Audience,
        DateTime? expires = null,
        byte[]? signingKey = null)
    {
        var claims = subject is null ? [] : new[] { new Claim("sub", subject) };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(signingKey ?? _factory.SigningKey),
            SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;
        var tokenExpires = expires ?? now.AddMinutes(5);
        var notBefore = tokenExpires <= now ? tokenExpires.AddMinutes(-1) : now.AddMinutes(-1);
        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            notBefore,
            tokenExpires,
            credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public byte[] SigningKey { get; } = RandomNumberGenerator.GetBytes(32);

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Issuer", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("Authentication:SigningKey", Convert.ToBase64String(SigningKey));
            builder.UseSetting("ConnectionStrings:PersonalLearning", "Host=localhost;Database=learning_test;Username=test");
        }
    }

    private sealed class AsymmetricApiFactory : WebApplicationFactory<Program>
    {
        private const string KeyId = "local-asymmetric-test-key";
        private readonly RSA _rsa = RSA.Create(2048);
        private readonly List<string> _metadataRequests = [];

        public IReadOnlyCollection<string> MetadataRequests => _metadataRequests;

        public string CreateToken()
        {
            var credentials = new SigningCredentials(
                new RsaSecurityKey(_rsa) { KeyId = KeyId },
                SecurityAlgorithms.RsaSha256);
            var now = DateTime.UtcNow;
            var token = new JwtSecurityToken(
                Issuer,
                Audience,
                [new Claim("sub", "asymmetric-user")],
                now.AddMinutes(-1),
                now.AddMinutes(5),
                credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Issuer", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("ConnectionStrings:PersonalLearning", "Host=localhost;Database=learning_test;Username=test");
            builder.ConfigureTestServices(services =>
            {
                services.Configure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options => options.Backchannel = new HttpClient(
                        new DiscoveryResponseHandler(_rsa.ExportParameters(false), _metadataRequests)));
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

        private sealed class DiscoveryResponseHandler(
            RSAParameters publicKey,
            List<string> metadataRequests) : HttpMessageHandler
        {
            private const string JwksUri = $"{Issuer}/.well-known/jwks.json";

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var path = request.RequestUri?.AbsolutePath ?? "";
                lock (metadataRequests)
                {
                    metadataRequests.Add(path);
                }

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
                    Content = new StringContent(responseContent ?? "")
                });
            }
        }
    }
}
