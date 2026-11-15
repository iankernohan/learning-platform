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
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.IntegrationTests;

public sealed class KnowledgeApiTests
{
    private const string OriginalText = "Neural networks learn patterns. Backpropagation adjusts weights.";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task ProcessingIsIdempotentAndOwnerCanCorrectReviewAndInspectHistory()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();

        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var firstGraph = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        using var retryResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var retryGraph = JsonDocument.Parse(await retryResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, processResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);
        var concepts = firstGraph.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
        Assert.Equal(2, concepts.Length);
        Assert.Equal(
            concepts.Select(concept => concept.GetProperty("id").GetGuid()),
            retryGraph.RootElement.GetProperty("concepts").EnumerateArray()
                .Select(concept => concept.GetProperty("id").GetGuid()));
        var network = concepts.Single(concept => concept.GetProperty("name").GetString() == "Neural network");
        var backprop = concepts.Single(concept => concept.GetProperty("name").GetString() == "Backpropagation");
        Assert.All(
            concepts,
            concept => Assert.Equal(sourceId, concept.GetProperty("sourceId").GetGuid()));
        Assert.Equal("Accepted", network.GetProperty("reviewStatus").GetString());
        Assert.Equal("NeedsReview", backprop.GetProperty("reviewStatus").GetString());

        var conceptId = backprop.GetProperty("id").GetGuid();
        var relationship = firstGraph.RootElement.GetProperty("relationships")[0];
        var relationshipId = relationship.GetProperty("id").GetGuid();
        Assert.Equal(sourceId, relationship.GetProperty("sourceId").GetGuid());
        Assert.Equal("Backpropagation adjusts weights.", relationship.GetProperty("evidence").GetString());
        using var correctionResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            JsonContent("name", "Backpropagation (corrected)", "definition", "Corrected definition."));
        using var acceptResponse = await owner.PostAsync($"/api/v1/knowledge/concepts/{conceptId}/accept", null);
        using var clarifyResponse = await owner.PostAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}/clarify",
            JsonContent("note", "Please clarify this relationship."));
        using var relationshipCorrectionResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}",
            JsonContent("type", "DependsOn"));
        using var rejectResponse = await owner.PostAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}/reject",
            null);

        Assert.Equal(HttpStatusCode.NoContent, correctionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, acceptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, clarifyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, relationshipCorrectionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, rejectResponse.StatusCode);

        using var knowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var knowledge = JsonDocument.Parse(await knowledgeResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, knowledgeResponse.StatusCode);
        Assert.Equal("Accepted", FindById(knowledge.RootElement.GetProperty("concepts"), conceptId)
            .GetProperty("reviewStatus").GetString());
        Assert.Equal("Rejected", FindById(knowledge.RootElement.GetProperty("relationships"), relationshipId)
            .GetProperty("reviewStatus").GetString());
        Assert.Equal(5, knowledge.RootElement.GetProperty("reviewHistory").GetArrayLength());
        Assert.All(
            knowledge.RootElement.GetProperty("reviewHistory").EnumerateArray(),
            reviewEvent => Assert.Equal("owner", reviewEvent.GetProperty("userId").GetString()));

        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        var persistedSource = sources.RootElement.GetProperty("items")[0];
        Assert.Equal(OriginalText, persistedSource.GetProperty("originalText").GetString());
        Assert.Equal("Completed", persistedSource.GetProperty("processingStatus").GetString());
        Assert.Equal(1, persistedSource.GetProperty("processingAttemptCount").GetInt32());

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var otherSourceKnowledge = await otherUser.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var otherSourceProcess = await otherUser.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var otherConceptCorrection = await otherUser.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            JsonContent("name", "Unauthorized", "definition", "Not allowed."));
        using var otherRelationshipReview = await otherUser.PostAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}/reject",
            null);
        Assert.Equal(HttpStatusCode.NotFound, otherSourceKnowledge.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherSourceProcess.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherConceptCorrection.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherRelationshipReview.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);
    }

    [PostgresFact]
    public async Task InvalidOutputPersistsSanitizedFailureAndCanBeRetried()
    {
        await using var factory = new KnowledgeApiFactory(invalidOutput: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();

        using var firstAttempt = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var secondAttempt = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        var source = sources.RootElement.GetProperty("items")[0];

        Assert.Equal(HttpStatusCode.UnprocessableEntity, firstAttempt.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, secondAttempt.StatusCode);
        Assert.Equal(2, factory.Processor.CallCount);
        Assert.Equal("Failed", source.GetProperty("processingStatus").GetString());
        Assert.Equal("invalid_extraction", source.GetProperty("processingErrorCode").GetString());
        Assert.Equal(2, source.GetProperty("processingAttemptCount").GetInt32());
        Assert.Equal(OriginalText, source.GetProperty("originalText").GetString());

        using var knowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var knowledge = JsonDocument.Parse(await knowledgeResponse.Content.ReadAsStringAsync());
        Assert.Empty(knowledge.RootElement.GetProperty("concepts").EnumerateArray());
        Assert.Empty(knowledge.RootElement.GetProperty("relationships").EnumerateArray());
    }

    private static JsonElement FindById(JsonElement items, Guid id) =>
        items.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == id);

    private static StringContent JsonContent(
        string name,
        string value,
        string? secondName = null,
        string? secondValue = null)
    {
        var content = secondName is null || secondValue is null
            ? JsonSerializer.Serialize(new Dictionary<string, string> { [name] = value }, JsonOptions)
            : JsonSerializer.Serialize(new Dictionary<string, string>
            {
                [name] = value,
                [secondName] = secondValue
            }, JsonOptions);
        return new StringContent(content, Encoding.UTF8, "application/json");
    }

    private sealed class KnowledgeApiFactory(bool invalidOutput = false) : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private const string Issuer = "https://knowledge.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly string _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        private string? _testConnectionString;
        private string? _schema;
        private readonly FakeKnowledgeProcessor _processor = new(invalidOutput);

        public FakeKnowledgeProcessor Processor => _processor;

        public async Task<HttpClient> CreateDatabaseClientAsync()
        {
            _schema = $"knowledge_tests_{Guid.NewGuid():N}";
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
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IKnowledgeProcessor>();
                services.AddSingleton<IKnowledgeProcessor>(_processor);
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

    private sealed class FakeKnowledgeProcessor(bool invalidOutput) : IKnowledgeProcessor
    {
        private int _callCount;

        public int CallCount => _callCount;

        public Task<KnowledgeExtractionContract> ExtractAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            var relationship = new ExtractedRelationship(
                invalidOutput ? "missing" : "network",
                "backprop",
                KnowledgeRelationshipType.Uses,
                "Backpropagation adjusts weights.",
                0.8,
                []);
            return Task.FromResult(new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    new ExtractedConcept(
                        "network",
                        "Neural network",
                        "A model that learns patterns.",
                        null,
                        "Neural networks learn patterns.",
                        0.96,
                        []),
                    new ExtractedConcept(
                        "backprop",
                        "Backpropagation",
                        "An algorithm for adjusting model weights.",
                        null,
                        "Backpropagation",
                        0.4,
                        [KnowledgeReviewFlag.Ambiguous])
                ],
                [relationship]));
        }
    }
}
