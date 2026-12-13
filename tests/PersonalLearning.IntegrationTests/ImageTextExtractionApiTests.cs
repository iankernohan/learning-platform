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
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.ImageTextExtraction;

namespace PersonalLearning.IntegrationTests;

public sealed class ImageTextExtractionApiTests
{
    private static readonly byte[] ValidPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];

    [Fact]
    public async Task StatusAndExtractRequireAuthentication()
    {
        await using var factory = new ImageExtractionApiFactory();
        using var client = factory.CreateClient();

        var statusResponse = await client.GetAsync("/api/v1/image-text-extraction/status");
        using var content = CreateMultipartImage(ValidPng, "image/png");
        var extractResponse = await client.PostAsync("/api/v1/image-text-extraction/extract", content);

        Assert.Equal(HttpStatusCode.Unauthorized, statusResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, extractResponse.StatusCode);
    }

    [Fact]
    public async Task StatusReportsDisabledByDefaultAndEnabledWhenActiveExtractorRegistered()
    {
        await using var defaultFactory = new ImageExtractionApiFactory();
        using var defaultClient = defaultFactory.CreateAuthenticatedClient();

        var defaultResponse = await defaultClient.GetAsync("/api/v1/image-text-extraction/status");
        var defaultBody = await defaultResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, defaultResponse.StatusCode);
        using var defaultJson = JsonDocument.Parse(defaultBody);
        Assert.False(defaultJson.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal(ImageTextExtractionOptions.DefaultMaxImageBytes, defaultJson.RootElement.GetProperty("maxImageBytes").GetInt32());
        Assert.Equal(ImageTextExtractionOptions.DefaultMaxPagesPerBatch, defaultJson.RootElement.GetProperty("maxPagesPerBatch").GetInt32());
        Assert.Equal(
            ["image/jpeg", "image/png", "image/webp"],
            defaultJson.RootElement.GetProperty("allowedMimeTypes").EnumerateArray().Select(item => item.GetString()));

        await using var enabledFactory = new ImageExtractionApiFactory(extractor: new FakeImageTextExtractor());
        using var enabledClient = enabledFactory.CreateAuthenticatedClient();

        var enabledResponse = await enabledClient.GetAsync("/api/v1/image-text-extraction/status");
        var enabledBody = await enabledResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, enabledResponse.StatusCode);
        using var enabledJson = JsonDocument.Parse(enabledBody);
        Assert.True(enabledJson.RootElement.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task StatusReportsEnabledWhenOpenAiConfigurationIsEnabled()
    {
        var openAiSettings = new Dictionary<string, string?>
        {
            ["ImageTextExtraction:Provider"] = "OpenAI",
            ["ImageTextExtraction:OpenAI:Enabled"] = "true",
            ["ImageTextExtraction:OpenAI:ApiKey"] = "synthetic-test-key",
            ["ImageTextExtraction:OpenAI:DataTransmissionApproved"] = "true",
            ["ImageTextExtraction:OpenAI:ProviderControlsVerified"] = "true",
            ["ImageTextExtraction:OpenAI:MaxOutputTokens"] = "2048",
            ["ImageTextExtraction:OpenAI:MaxRequestBytes"] = "6291456",
            ["ImageTextExtraction:OpenAI:MaxResponseBytes"] = "262144",
            ["ImageTextExtraction:OpenAI:MaxRequestsPerProcess"] = "10",
            ["ImageTextExtraction:OpenAI:MaxRetries"] = "1",
            ["ImageTextExtraction:OpenAI:RequestTimeoutSeconds"] = "10"
        };

        await using var factory = new ImageExtractionApiFactory(extraSettings: openAiSettings);
        using var client = factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/image-text-extraction/status");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(body);
        Assert.True(json.RootElement.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task ExtractReturns428WhenConsentIsMissingOrWithdrawn()
    {
        var fakeExtractor = new FakeImageTextExtractor();
        await using var factory = new ImageExtractionApiFactory(
            consentGate: new DenyingProviderConsentGate(),
            extractor: fakeExtractor);
        using var client = factory.CreateAuthenticatedClient();
        using var content = CreateMultipartImage(ValidPng, "image/png");

        var response = await client.PostAsync("/api/v1/image-text-extraction/extract", content);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
        Assert.False(fakeExtractor.WasCalled);
    }

    [Fact]
    public async Task ExtractReturns503WhenUnavailable()
    {
        await using var factory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate());
        using var client = factory.CreateAuthenticatedClient();
        using var content = CreateMultipartImage(ValidPng, "image/png");

        var response = await client.PostAsync("/api/v1/image-text-extraction/extract", content);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task ExtractReturns400OnMissingOrEmptyFile()
    {
        await using var factory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: new FakeImageTextExtractor());
        using var client = factory.CreateAuthenticatedClient();

        using var missingFileContent = new MultipartFormDataContent();
        missingFileContent.Add(new StringContent("Biology"), "subject");
        var missingResponse = await client.PostAsync("/api/v1/image-text-extraction/extract", missingFileContent);

        using var emptyFileContent = CreateMultipartImage([], "image/png");
        var emptyResponse = await client.PostAsync("/api/v1/image-text-extraction/extract", emptyFileContent);

        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, emptyResponse.StatusCode);
    }

    [Fact]
    public async Task ExtractReturns413OnOversizedUpload()
    {
        await using var factory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: new FakeImageTextExtractor(),
            maxImageBytes: 256);
        using var client = factory.CreateAuthenticatedClient();

        var oversized = new byte[512];
        ValidPng.CopyTo(oversized, 0);
        using var content = CreateMultipartImage(oversized, "image/png");

        var response = await client.PostAsync("/api/v1/image-text-extraction/extract", content);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task ExtractReturns415OnUnsupportedOrSpoofedMediaType()
    {
        await using var factory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: new FakeImageTextExtractor());
        using var client = factory.CreateAuthenticatedClient();

        using var unsupportedContent = CreateMultipartImage(ValidPng, "image/svg+xml");
        var unsupportedResponse = await client.PostAsync("/api/v1/image-text-extraction/extract", unsupportedContent);

        var spoofedPayload = Encoding.UTF8.GetBytes("<html>not a jpeg</html>");
        using var spoofedContent = CreateMultipartImage(spoofedPayload, "image/jpeg");
        var spoofedResponse = await client.PostAsync("/api/v1/image-text-extraction/extract", spoofedContent);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, unsupportedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, spoofedResponse.StatusCode);
    }

    [Fact]
    public async Task ExtractReturns200WithNormalizedMarkdownWarningsAndIllegibleFlag()
    {
        var fakeExtractor = new FakeImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult(
                "# Lecture Notes\r\n\r\n\r\n• Concept A\r\n\t◦ Detail [illegible]  ",
                ["Faint handwriting on line 2"],
                true,
                "gpt-6-luna")
        };

        await using var factory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: fakeExtractor);
        using var client = factory.CreateAuthenticatedClient();
        using var content = CreateMultipartImage(
            ValidPng,
            "image/png",
            subject: "  Biology ",
            topic: "Mitosis",
            highAccuracy: "true");

        var response = await client.PostAsync("/api/v1/image-text-extraction/extract", content);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(fakeExtractor.WasCalled);
        Assert.Equal("Biology", fakeExtractor.LastRequest!.Subject);
        Assert.Equal("Mitosis", fakeExtractor.LastRequest.Topic);
        Assert.True(fakeExtractor.LastRequest.HighAccuracy);

        using var json = JsonDocument.Parse(body);
        Assert.Equal(
            "# Lecture Notes\n\n- Concept A\n  - Detail [illegible]",
            json.RootElement.GetProperty("extractedMarkdown").GetString());
        Assert.Equal(
            ["Faint handwriting on line 2"],
            json.RootElement.GetProperty("warnings").EnumerateArray().Select(item => item.GetString()));
        Assert.True(json.RootElement.GetProperty("hasIllegibleText").GetBoolean());
    }

    [Fact]
    public async Task ExtractHandlesUploadsAboveDefaultMemoryThresholdInMemory()
    {
        var largePng = new byte[128 * 1024];
        ValidPng.CopyTo(largePng, 0);

        await using var factory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: new FakeImageTextExtractor());
        using var client = factory.CreateAuthenticatedClient();
        using var content = CreateMultipartImage(largePng, "image/png");

        var response = await client.PostAsync("/api/v1/image-text-extraction/extract", content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ExtractReturns422WhenExtractorReturnsInvalidOutputAnd502OnProviderFailure()
    {
        var invalidExtractor = new FakeImageTextExtractor
        {
            NextResult = new ImageTextExtractionResult("Text", Array.Empty<string>(), false, " ")
        };
        await using var invalidFactory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: invalidExtractor);
        using var invalidClient = invalidFactory.CreateAuthenticatedClient();
        using var invalidContent = CreateMultipartImage(ValidPng, "image/png");

        var invalidResponse = await invalidClient.PostAsync("/api/v1/image-text-extraction/extract", invalidContent);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidResponse.StatusCode);

        var failingExtractor = new FakeImageTextExtractor
        {
            ExceptionToThrow = new ImageTextExtractionProviderException("Upstream failure")
        };
        await using var failingFactory = new ImageExtractionApiFactory(
            consentGate: new PermissiveProviderConsentGate(),
            extractor: failingExtractor);
        using var failingClient = failingFactory.CreateAuthenticatedClient();
        using var failingContent = CreateMultipartImage(ValidPng, "image/png");

        var failingResponse = await failingClient.PostAsync("/api/v1/image-text-extraction/extract", failingContent);
        Assert.Equal(HttpStatusCode.BadGateway, failingResponse.StatusCode);
    }

    private static MultipartFormDataContent CreateMultipartImage(
        byte[] bytes,
        string contentType,
        string? subject = null,
        string? topic = null,
        string? highAccuracy = null)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "image", "notes.png");

        if (subject is not null)
        {
            form.Add(new StringContent(subject), "subject");
        }

        if (topic is not null)
        {
            form.Add(new StringContent(topic), "topic");
        }

        if (highAccuracy is not null)
        {
            form.Add(new StringContent(highAccuracy), "highAccuracy");
        }

        return form;
    }

    private sealed class ImageExtractionApiFactory(
        IProviderConsentGate? consentGate = null,
        IImageTextExtractor? extractor = null,
        int? maxImageBytes = null,
        IReadOnlyDictionary<string, string?>? extraSettings = null) : WebApplicationFactory<Program>
    {
        private const string Issuer = "https://supabase.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKeyBytes = RandomNumberGenerator.GetBytes(32);

        public HttpClient CreateAuthenticatedClient(string subject = "image-user-1")
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                CreateToken(subject));
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Authentication:Issuer", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("Authentication:SigningKey", Convert.ToBase64String(_signingKeyBytes));

            if (maxImageBytes.HasValue)
            {
                builder.UseSetting("ImageTextExtraction:MaxImageBytes", maxImageBytes.Value.ToString());
            }

            if (extraSettings is not null)
            {
                foreach (var pair in extraSettings)
                {
                    builder.UseSetting(pair.Key, pair.Value);
                }
            }

            builder.ConfigureServices(services =>
            {
                if (consentGate is not null)
                {
                    services.RemoveAll<IProviderConsentGate>();
                    services.AddSingleton(consentGate);
                }

                if (extractor is not null)
                {
                    services.RemoveAll<IImageTextExtractor>();
                    services.AddSingleton(extractor);
                }
            });
        }

        private string CreateToken(string subject)
        {
            var credentials = new SigningCredentials(
                new SymmetricSecurityKey(_signingKeyBytes),
                SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(
                issuer: Issuer,
                audience: Audience,
                claims: [new Claim("sub", subject)],
                notBefore: DateTime.UtcNow.AddMinutes(-1),
                expires: DateTime.UtcNow.AddMinutes(10),
                signingCredentials: credentials);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }

    private sealed class DenyingProviderConsentGate : IProviderConsentGate
    {
        public Task EnsureGrantedAsync(CancellationToken cancellationToken) =>
            throw new ProviderConsentRequiredException();
    }

    private sealed class FakeImageTextExtractor : IImageTextExtractor
    {
        public bool WasCalled { get; private set; }

        public ImageTextExtractionRequest? LastRequest { get; private set; }

        public Exception? ExceptionToThrow { get; set; }

        public ImageTextExtractionResult NextResult { get; set; } = new(
            "Extracted text",
            Array.Empty<string>(),
            false,
            "fake-model");

        public Task<ImageTextExtractionResult> ExtractAsync(
            ImageTextExtractionRequest request,
            CancellationToken cancellationToken)
        {
            WasCalled = true;
            LastRequest = request;
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            return Task.FromResult(NextResult);
        }
    }
}
