using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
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
}
