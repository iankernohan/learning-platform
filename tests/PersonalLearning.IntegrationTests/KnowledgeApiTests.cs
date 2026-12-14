using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Api.Knowledge;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Infrastructure.Persistence;
using PersonalLearning.Infrastructure.Scheduling;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public sealed class KnowledgeApiTests
{
    private const string OriginalText =
        "Neural networks learn patterns. A neural network is a model that learns patterns. Backpropagation adjusts weights. " +
        "Neural networks classify examples with learned patterns. In supervised learning, a network adjusts weights to reduce prediction error.";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions SchedulingStateJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void ConceptCorrectionRequestDistinguishesOmittedEvidenceFromExplicitNull()
    {
        var omitted = JsonSerializer.Deserialize<CorrectKnowledgeConceptRequest>(
            """{"name":"Concept","definition":"A definition."}""",
            JsonOptions);
        var cleared = JsonSerializer.Deserialize<CorrectKnowledgeConceptRequest>(
            """{"name":"Concept","definition":"A definition.","applicationEvidence":null}""",
            JsonOptions);
        var supplied = JsonSerializer.Deserialize<CorrectKnowledgeConceptRequest>(
            """{"name":"Concept","definition":"A definition.","applicationEvidence":"an excerpt"}""",
            JsonOptions);

        Assert.NotNull(omitted);
        Assert.False(omitted.HasApplicationEvidence);
        Assert.NotNull(cleared);
        Assert.True(cleared.HasApplicationEvidence);
        Assert.Null(cleared.ApplicationEvidence);
        Assert.NotNull(supplied);
        Assert.True(supplied.HasApplicationEvidence);
        Assert.Equal("an excerpt", supplied.ApplicationEvidence);
    }

    [PostgresFact]
    public async Task ConsentIsOwnerScopedAndMustBeGrantedAndCurrentForExtractionAndRetrieval()
    {
        await using var factory = new KnowledgeApiFactory(enforceProviderConsent: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        using var otherUser = factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));

        using var createResponse = await owner.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();

        using var initialConsentResponse = await owner.GetAsync("/api/v1/provider-consent");
        using var initialConsent = JsonDocument.Parse(await initialConsentResponse.Content.ReadAsStringAsync());
        using var otherConsentResponse = await otherUser.GetAsync("/api/v1/provider-consent");
        using var otherConsent = JsonDocument.Parse(await otherConsentResponse.Content.ReadAsStringAsync());
        using var blockedExtraction = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/process",
            null);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, initialConsentResponse.StatusCode);
        Assert.False(initialConsent.RootElement.GetProperty("isGranted").GetBoolean());
        Assert.False(otherConsent.RootElement.GetProperty("isGranted").GetBoolean());
        Assert.Equal(HttpStatusCode.PreconditionRequired, blockedExtraction.StatusCode);
        Assert.Equal(0, factory.Processor.CallCount);

        using (var sourceScope = factory.Services.CreateAsyncScope())
        {
            var dbContext = sourceScope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var persistedSource = await dbContext.LearningSources.SingleAsync();
            Assert.Equal(OriginalText, persistedSource.OriginalContent);
            Assert.Equal(KnowledgeProcessingStatus.Pending, persistedSource.ProcessingStatus);
        }

        using var grantResponse = await owner.PostAsync(
            "/api/v1/provider-consent",
            JsonContent(new
            {
                accepted = true,
                disclosureVersion = ProviderConsentService.CurrentDisclosureVersion
            }));
        using var granted = JsonDocument.Parse(await grantResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, grantResponse.StatusCode);
        Assert.True(granted.RootElement.GetProperty("isGranted").GetBoolean());

        using var extractionResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/process",
            null);
        Assert.Equal(HttpStatusCode.OK, extractionResponse.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);

        using var otherWithdrawal = await otherUser.DeleteAsync("/api/v1/provider-consent");
        using var ownerAfterOtherWithdrawalResponse = await owner.GetAsync("/api/v1/provider-consent");
        using var ownerAfterOtherWithdrawal = JsonDocument.Parse(
            await ownerAfterOtherWithdrawalResponse.Content.ReadAsStringAsync());
        using var withdrawal = await owner.DeleteAsync("/api/v1/provider-consent");
        using var withdrawnResponse = await owner.GetAsync("/api/v1/provider-consent");
        using var withdrawn = JsonDocument.Parse(await withdrawnResponse.Content.ReadAsStringAsync());
        using var blockedGeneration = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        Assert.Equal(HttpStatusCode.NoContent, otherWithdrawal.StatusCode);
        Assert.True(ownerAfterOtherWithdrawal.RootElement.GetProperty("isGranted").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, withdrawal.StatusCode);
        Assert.False(withdrawn.RootElement.GetProperty("isGranted").GetBoolean());
        Assert.Equal(
            JsonValueKind.String,
            withdrawn.RootElement.GetProperty("withdrawnAt").ValueKind);
        Assert.Equal(HttpStatusCode.PreconditionRequired, blockedGeneration.StatusCode);
        Assert.Equal(0, factory.RetrievalGenerator.CallCount);

        using var renewedConsent = await owner.PostAsync(
            "/api/v1/provider-consent",
            JsonContent(new
            {
                accepted = true,
                disclosureVersion = ProviderConsentService.CurrentDisclosureVersion
            }));
        using var generationResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        Assert.Equal(HttpStatusCode.OK, renewedConsent.StatusCode);
        Assert.Equal(HttpStatusCode.OK, generationResponse.StatusCode);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);

        using var crossOwnerExtraction = await otherUser.PostAsync(
            $"/api/v1/sources/{sourceId}/process",
            null);
        Assert.Equal(HttpStatusCode.NotFound, crossOwnerExtraction.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);
    }

    [PostgresFact]
    public async Task MissingExtractionConfigurationFailsAfterConsentWithoutLosingSource()
    {
        await using var factory = new KnowledgeApiFactory(
            enforceProviderConsent: true,
            replaceKnowledgeProcessor: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        using var createResponse = await owner.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var grantResponse = await owner.PostAsync(
            "/api/v1/provider-consent",
            JsonContent(new
            {
                accepted = true,
                disclosureVersion = ProviderConsentService.CurrentDisclosureVersion
            }));

        using var processResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/process",
            null);
        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, grantResponse.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, processResponse.StatusCode);
        Assert.Equal(
            OriginalText,
            sources.RootElement.GetProperty("items")[0].GetProperty("originalText").GetString());
    }

    [PostgresFact]
    public async Task MissingRetrievalConfigurationDoesNotPersistGeneratedItems()
    {
        await using var factory = new KnowledgeApiFactory(
            enforceProviderConsent: true,
            replaceRetrievalGenerator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        using var createResponse = await owner.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var grantResponse = await owner.PostAsync(
            "/api/v1/provider-consent",
            JsonContent(new
            {
                accepted = true,
                disclosureVersion = ProviderConsentService.CurrentDisclosureVersion
            }));
        using var extractionResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/process",
            null);

        using var generationResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        using var itemsResponse = await owner.GetAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items");
        using var items = JsonDocument.Parse(await itemsResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, grantResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, extractionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, generationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, itemsResponse.StatusCode);
        Assert.Empty(items.RootElement.EnumerateArray());
    }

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
        var initialReviewHistory = firstGraph.RootElement.GetProperty("reviewHistory");
        Assert.Equal(2, initialReviewHistory.GetArrayLength());
        var autoAcceptEvent = initialReviewHistory.EnumerateArray()
            .Single(reviewEvent => reviewEvent.GetProperty("conceptId").ValueKind != JsonValueKind.Null);
        Assert.Equal("AutoAccept", autoAcceptEvent.GetProperty("action").GetString());
        Assert.Equal("System", autoAcceptEvent.GetProperty("actor").GetString());
        Assert.Equal("owner", autoAcceptEvent.GetProperty("userId").GetString());
        Assert.Equal("NeedsReview", autoAcceptEvent.GetProperty("oldValue").GetString());
        Assert.Equal("Accepted", autoAcceptEvent.GetProperty("newValue").GetString());
        var relationshipAutoAcceptEvent = initialReviewHistory.EnumerateArray()
            .Single(reviewEvent => reviewEvent.GetProperty("relationshipId").ValueKind != JsonValueKind.Null);
        Assert.Equal("AutoAccept", relationshipAutoAcceptEvent.GetProperty("action").GetString());
        Assert.Equal("System", relationshipAutoAcceptEvent.GetProperty("actor").GetString());
        Assert.Equal(
            initialReviewHistory.EnumerateArray().Select(reviewEvent => reviewEvent.GetProperty("id").GetGuid()),
            retryGraph.RootElement.GetProperty("reviewHistory").EnumerateArray()
                .Select(reviewEvent => reviewEvent.GetProperty("id").GetGuid()));

        var conceptId = backprop.GetProperty("id").GetGuid();
        var relationship = firstGraph.RootElement.GetProperty("relationships")[0];
        var relationshipId = relationship.GetProperty("id").GetGuid();
        Assert.Equal(sourceId, relationship.GetProperty("sourceId").GetGuid());
        Assert.Equal("Backpropagation adjusts weights.", relationship.GetProperty("evidence").GetString());
        Assert.Equal("Accepted", relationship.GetProperty("reviewStatus").GetString());
        using var correctionResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            JsonContent("name", "Backpropagation (corrected)", "definition", "Corrected definition."));
        using var acceptResponse = await owner.PostAsync($"/api/v1/knowledge/concepts/{conceptId}/accept", null);
        using var acceptNetworkResponse = await owner.PostAsync(
            $"/api/v1/knowledge/concepts/{network.GetProperty("id").GetGuid()}/accept",
            null);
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
        Assert.Equal(HttpStatusCode.NoContent, acceptNetworkResponse.StatusCode);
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
        Assert.Equal(8, knowledge.RootElement.GetProperty("reviewHistory").GetArrayLength());
        Assert.All(
            knowledge.RootElement.GetProperty("reviewHistory").EnumerateArray(),
            reviewEvent => Assert.Equal("owner", reviewEvent.GetProperty("userId").GetString()));
        Assert.All(
            knowledge.RootElement.GetProperty("reviewHistory").EnumerateArray().Take(2),
            reviewEvent => Assert.Equal("System", reviewEvent.GetProperty("actor").GetString()));
        Assert.All(
            knowledge.RootElement.GetProperty("reviewHistory").EnumerateArray().Skip(2),
            reviewEvent => Assert.Equal("User", reviewEvent.GetProperty("actor").GetString()));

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
    public async Task OwnerCanCompleteTheFullLearningLifecycleWithPersistedProvenanceHistoryAndSchedule()
    {
        await using var factory = new KnowledgeApiFactory(useFakeEvaluator: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var sourceId = created.RootElement.GetProperty("id").GetGuid();

        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var processed = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, processResponse.StatusCode);
        var conceptToAccept = processed.RootElement.GetProperty("concepts").EnumerateArray()
            .Single(concept => concept.GetProperty("name").GetString() == "Backpropagation");
        var conceptId = conceptToAccept.GetProperty("id").GetGuid();
        Assert.Equal("NeedsReview", conceptToAccept.GetProperty("reviewStatus").GetString());

        using var acceptResponse = await owner.PostAsync(
            $"/api/v1/knowledge/concepts/{conceptId}/accept",
            null);
        Assert.Equal(HttpStatusCode.NoContent, acceptResponse.StatusCode);

        using var knowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var knowledge = JsonDocument.Parse(await knowledgeResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, knowledgeResponse.StatusCode);
        var acceptedConceptIds = knowledge.RootElement.GetProperty("concepts").EnumerateArray()
            .Where(concept => concept.GetProperty("reviewStatus").GetString() == "Accepted")
            .Select(concept => concept.GetProperty("id").GetGuid())
            .ToArray();
        Assert.Contains(conceptId, acceptedConceptIds);
        var ownerAcceptance = knowledge.RootElement.GetProperty("reviewHistory").EnumerateArray()
            .Single(review =>
                review.GetProperty("conceptId").ValueKind != JsonValueKind.Null &&
                review.GetProperty("conceptId").GetGuid() == conceptId);
        Assert.Equal("Accept", ownerAcceptance.GetProperty("action").GetString());
        Assert.Equal("User", ownerAcceptance.GetProperty("actor").GetString());
        Assert.Equal("owner", ownerAcceptance.GetProperty("userId").GetString());

        using var generationResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        using var generated = JsonDocument.Parse(await generationResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, generationResponse.StatusCode);
        var retrievalItem = Assert.Single(generated.RootElement.EnumerateArray());
        var retrievalItemId = retrievalItem.GetProperty("id").GetGuid();
        var answer = retrievalItem.GetProperty("referenceAnswer").GetString()!;
        Assert.Equal(sourceId, retrievalItem.GetProperty("sourceId").GetGuid());
        Assert.All(
            retrievalItem.GetProperty("concepts").EnumerateArray(),
            link =>
            {
                var linkedConceptId = link.GetProperty("conceptId").GetGuid();
                Assert.Contains(linkedConceptId, acceptedConceptIds);
                Assert.Contains(linkedConceptId, factory.RetrievalGenerator.LastConceptIds);
            });

        SchedulingState initialState;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var persistedItem = await dbContext.RetrievalItems
                .AsNoTracking()
                .SingleAsync(item => item.Id == retrievalItemId);
            initialState = (await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == retrievalItemId))
                .ToSchedulingState();
            Assert.Equal(SchedulingCardState.New, initialState.State);
            Assert.InRange(
                (initialState.Due - persistedItem.CreatedAt.ToUniversalTime().AddHours(24)).Duration(),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(1));
        }

        using var defaultStartResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        Assert.Equal(HttpStatusCode.NoContent, defaultStartResponse.StatusCode);

        using var startResponse = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { includeEarlyNew = true }));
        using var started = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var currentItem = started.RootElement.GetProperty("currentItem");
        var sessionItemId = currentItem.GetProperty("sessionItemId").GetGuid();
        Assert.Equal(retrievalItemId, currentItem.GetProperty("retrievalItemId").GetGuid());

        using var answerResponse = await owner.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer, isFollowUp = false }));
        using var answered = JsonDocument.Parse(await answerResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, answerResponse.StatusCode);
        Assert.Equal(
            "Good",
            answered.RootElement.GetProperty("currentItem").GetProperty("evaluation")
                .GetProperty("suggestedRating").GetString());

        using var confirmResponse = await owner.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/confirm",
            JsonContent(new { sessionItemId, rating = "Good" }));
        using var confirmed = JsonDocument.Parse(await confirmResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);
        Assert.Equal(1, confirmed.RootElement.GetProperty("progress").GetProperty("completedItems").GetInt32());

        using var historyResponse = await owner.GetAsync("/api/v1/review-sessions/history");
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var historyItem = Assert.Single(history.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(retrievalItemId, historyItem.GetProperty("retrievalItemId").GetGuid());
        Assert.Equal(answer, historyItem.GetProperty("answer").GetString());
        Assert.Equal("Good", historyItem.GetProperty("confirmedRating").GetString());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var reviewLog = await dbContext.ReviewLogs
                .AsNoTracking()
                .SingleAsync(log => log.RetrievalItemId == retrievalItemId);
            var loggedState = JsonSerializer.Deserialize<SchedulingState>(
                reviewLog.SchedulingStateJson,
                SchedulingStateJsonOptions);
            var persistedState = (await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == retrievalItemId))
                .ToSchedulingState();
            Assert.NotNull(loggedState);
            Assert.Equal("owner", reviewLog.UserId);
            Assert.Equal("Good", reviewLog.ConfirmedRating);
            Assert.Equal(retrievalItemId, loggedState.CardId);

            var expectedState = new FsrsSchedulingEngine().Review(
                initialState,
                SchedulingRating.Good,
                loggedState.LastReview!.Value);
            Assert.Equal(expectedState, loggedState);
            Assert.Equal(SchedulingCardState.Review, persistedState.State);
            Assert.Null(persistedState.Step);
            Assert.True(persistedState.Due - persistedState.LastReview!.Value >= TimeSpan.FromDays(2));
            Assert.Equal(loggedState.State, persistedState.State);
            Assert.Equal(loggedState.Stability, persistedState.Stability);
            Assert.Equal(loggedState.Difficulty, persistedState.Difficulty);
            Assert.Equal(loggedState.Step, persistedState.Step);
            Assert.InRange(
                (loggedState.Due - persistedState.Due).Duration(),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(1));
            Assert.NotNull(persistedState.LastReview);
            Assert.InRange(
                (loggedState.LastReview!.Value - persistedState.LastReview!.Value).Duration(),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(1));
            Assert.Single(await dbContext.ReviewLogs.AsNoTracking().ToArrayAsync());
            var persistedSource = await dbContext.LearningSources
                .AsNoTracking()
                .SingleAsync(source => source.Id == sourceId);
            Assert.Equal(OriginalText, persistedSource.OriginalContent);
        }

        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, sourcesResponse.StatusCode);
        var persistedSourceResponse = sources.RootElement.GetProperty("items").EnumerateArray()
            .Single(source => source.GetProperty("id").GetGuid() == sourceId);
        Assert.Equal(OriginalText, persistedSourceResponse.GetProperty("originalText").GetString());
        Assert.Equal(1, factory.Processor.CallCount);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);
    }

    [PostgresFact]
    public async Task ExpiredLeaseCanBeReclaimedAndFencesTheStaleProcessorAttempt()
    {
        await using var factory = new KnowledgeApiFactory(blockFirstCall: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();

        var staleAttempt = owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        await factory.Processor.FirstCallStarted;
        using var inProgressResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        Assert.Equal(HttpStatusCode.Conflict, inProgressResponse.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);

        await factory.ExpireProcessingLeaseAsync(sourceId);
        using var reclaimedResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        factory.Processor.ReleaseFirstCall();
        using var staleResponse = await staleAttempt;

        Assert.Equal(HttpStatusCode.OK, reclaimedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, staleResponse.StatusCode);
        Assert.Equal(2, factory.Processor.CallCount);

        using var knowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var knowledge = JsonDocument.Parse(await knowledgeResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, knowledgeResponse.StatusCode);
        Assert.Equal(2, knowledge.RootElement.GetProperty("concepts").GetArrayLength());
        Assert.Equal(1, knowledge.RootElement.GetProperty("relationships").GetArrayLength());

        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        var persistedSource = sources.RootElement.GetProperty("items")[0];
        Assert.Equal("Completed", persistedSource.GetProperty("processingStatus").GetString());
        Assert.Equal(2, persistedSource.GetProperty("processingAttemptCount").GetInt32());

        using var legacyCreateResponse = await owner.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", OriginalText));
        using var legacyCreated = JsonDocument.Parse(await legacyCreateResponse.Content.ReadAsStringAsync());
        var legacySourceId = legacyCreated.RootElement.GetProperty("id").GetGuid();
        await factory.MarkLegacyProcessingWithoutLeaseAsync(legacySourceId);
        using var legacyRecoveryResponse = await owner.PostAsync(
            $"/api/v1/sources/{legacySourceId}/process",
            null);
        Assert.Equal(HttpStatusCode.OK, legacyRecoveryResponse.StatusCode);
        Assert.Equal(3, factory.Processor.CallCount);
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
        Assert.Equal(4, factory.Processor.CallCount);
        Assert.Equal("Failed", source.GetProperty("processingStatus").GetString());
        Assert.Equal("invalid_extraction", source.GetProperty("processingErrorCode").GetString());
        Assert.Equal(2, source.GetProperty("processingAttemptCount").GetInt32());
        Assert.Equal(OriginalText, source.GetProperty("originalText").GetString());

        using var knowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var knowledge = JsonDocument.Parse(await knowledgeResponse.Content.ReadAsStringAsync());
        Assert.Empty(knowledge.RootElement.GetProperty("concepts").EnumerateArray());
        Assert.Empty(knowledge.RootElement.GetProperty("relationships").EnumerateArray());
    }

    [PostgresFact]
    public async Task RetrievalGenerationIsSourceLinkedOwnerScopedAndIdempotent()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var knowledge = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        var acceptedConceptId = knowledge.RootElement.GetProperty("concepts").EnumerateArray()
            .Single(concept => concept.GetProperty("reviewStatus").GetString() == "Accepted")
            .GetProperty("id").GetGuid();

        using var firstResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var firstItems = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        using var retryResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var retryItems = JsonDocument.Parse(await retryResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);
        Assert.Equal(new[] { acceptedConceptId }, factory.RetrievalGenerator.LastConceptIds);
        var firstItem = Assert.Single(firstItems.RootElement.EnumerateArray());
        var itemId = firstItem.GetProperty("id").GetGuid();
        Assert.Equal(itemId, retryItems.RootElement[0].GetProperty("id").GetGuid());
        Assert.Equal(sourceId, firstItem.GetProperty("sourceId").GetGuid());
        Assert.Equal("Recall", firstItem.GetProperty("exerciseType").GetString());
        Assert.True(firstItem.GetProperty("isActive").GetBoolean());
        Assert.Equal("What is Neural network?", firstItem.GetProperty("prompt").GetString());
        Assert.Equal(
            "Neural network: A neural network is a model that learns patterns.",
            firstItem.GetProperty("referenceAnswer").GetString());
        Assert.Contains("approved definition", firstItem.GetProperty("evaluationRubric").GetString());
        Assert.Equal(
            acceptedConceptId,
            firstItem.GetProperty("concepts")[0].GetProperty("conceptId").GetGuid());
        Assert.Equal(
            "A neural network is a model that learns patterns.",
            firstItem.GetProperty("concepts")[0].GetProperty("evidence").GetString());
        Assert.Equal("New", firstItem.GetProperty("schedule").GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, firstItem.GetProperty("schedule").GetProperty("lastReview").ValueKind);

        SchedulingState reviewedState;
        SchedulingState initialState;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var persistedState = await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == itemId);
            initialState = persistedState.ToSchedulingState();
            Assert.NotNull(initialState);
            Assert.Equal(itemId, initialState.CardId);
            Assert.Equal(SchedulingCardState.New, initialState.State);
            Assert.Null(initialState.LastReview);
            Assert.Equal(
                initialState.Due,
                firstItem.GetProperty("schedule").GetProperty("due").GetDateTimeOffset());
        }

        var reviewTime = DateTimeOffset.UtcNow.AddSeconds(1);
        reviewTime = new DateTimeOffset(reviewTime.Ticks - (reviewTime.Ticks % 10), TimeSpan.Zero);
        var engine = new FsrsSchedulingEngine();
        await Task.WhenAll(
            ApplyRatingAsync(factory, itemId, "owner", engine, SchedulingRating.Good, reviewTime),
            ApplyRatingAsync(factory, itemId, "owner", engine, SchedulingRating.Again, reviewTime));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stateRepository = scope.ServiceProvider.GetRequiredService<ISchedulingStateRepository>();
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var persistedState = await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == itemId);
            reviewedState = persistedState.ToSchedulingState();
            Assert.NotNull(reviewedState.LastReview);
            Assert.Null(await stateRepository.ReviewAndUpdateAsync(
                itemId,
                "other-user",
                state => state,
                CancellationToken.None));
        }

        var goodThenAgain = engine.Review(
            engine.Review(initialState, SchedulingRating.Good, reviewTime),
            SchedulingRating.Again,
            reviewTime);
        var againThenGood = engine.Review(
            engine.Review(initialState, SchedulingRating.Again, reviewTime),
            SchedulingRating.Good,
            reviewTime);
        Assert.Contains(reviewedState, new[] { goodThenAgain, againThenGood });

        using var sourceItemsResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        using var sourceItems = JsonDocument.Parse(await sourceItemsResponse.Content.ReadAsStringAsync());
        using var itemResponse = await owner.GetAsync($"/api/v1/retrieval-items/{itemId}");
        using var item = JsonDocument.Parse(await itemResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, sourceItemsResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, itemResponse.StatusCode);
        Assert.Equal(itemId, sourceItems.RootElement[0].GetProperty("id").GetGuid());
        Assert.Equal(itemId, item.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("Review", sourceItems.RootElement[0].GetProperty("schedule").GetProperty("state").GetString());
        Assert.Equal(
            reviewedState.Due,
            sourceItems.RootElement[0].GetProperty("schedule").GetProperty("due").GetDateTimeOffset());
        Assert.Equal("Review", item.RootElement.GetProperty("schedule").GetProperty("state").GetString());
        Assert.Equal(
            reviewedState.Due,
            item.RootElement.GetProperty("schedule").GetProperty("due").GetDateTimeOffset());
        Assert.Equal(
            reviewedState.Stability,
            item.RootElement.GetProperty("schedule").GetProperty("stability").GetDouble());
        Assert.Equal(
            reviewedState.Difficulty,
            item.RootElement.GetProperty("schedule").GetProperty("difficulty").GetDouble());

        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        Assert.Equal(OriginalText, sources.RootElement.GetProperty("items")[0].GetProperty("originalText").GetString());

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var crossUserSourceItems = await otherUser.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        using var crossUserItem = await otherUser.GetAsync($"/api/v1/retrieval-items/{itemId}");
        using var missingSourceItems = await owner.GetAsync($"/api/v1/sources/{Guid.NewGuid()}/retrieval-items");
        using var missingItem = await owner.GetAsync($"/api/v1/retrieval-items/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, crossUserSourceItems.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserItem.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingSourceItems.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingItem.StatusCode);
    }

    private static async Task<SchedulingState?> ApplyRatingAsync(
        KnowledgeApiFactory factory,
        Guid itemId,
        string userId,
        ISchedulingEngine engine,
        SchedulingRating rating,
        DateTimeOffset reviewedAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ISchedulingStateRepository>();
        return await repository.ReviewAndUpdateAsync(
            itemId,
            userId,
            state => engine.Review(state, rating, reviewedAt),
            CancellationToken.None);
    }

    [PostgresFact]
    public async Task ConnectionGenerationRequiresAndPersistsAcceptedRelationshipSnapshot()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var knowledge = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        var concepts = knowledge.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
        var backpropId = concepts.Single(concept => concept.GetProperty("name").GetString() == "Backpropagation")
            .GetProperty("id").GetGuid();
        var relationshipId = knowledge.RootElement.GetProperty("relationships")[0].GetProperty("id").GetGuid();
        using var acceptConceptResponse = await owner.PostAsync(
            $"/api/v1/knowledge/concepts/{backpropId}/accept",
            null);
        using var acceptRelationshipResponse = await owner.PostAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}/accept",
            null);
        factory.RetrievalGenerator.GenerateConnection = true;

        using var firstResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var firstItems = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        using var retryResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var retryItems = JsonDocument.Parse(await retryResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, acceptConceptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, acceptRelationshipResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);
        var item = Assert.Single(firstItems.RootElement.EnumerateArray());
        Assert.Equal("Connection", item.GetProperty("exerciseType").GetString());
        Assert.Equal("Neural network uses Backpropagation.", item.GetProperty("referenceAnswer").GetString());
        Assert.Contains(
            "Do not award credit for denying the relationship",
            item.GetProperty("evaluationRubric").GetString(),
            StringComparison.Ordinal);
        Assert.Equal(2, item.GetProperty("concepts").GetArrayLength());
        Assert.Equal(relationshipId, item.GetProperty("relationship").GetProperty("relationshipId").GetGuid());
        Assert.Equal(
            "Backpropagation adjusts weights.",
            item.GetProperty("relationship").GetProperty("evidence").GetString());
        Assert.Equal(
            relationshipId,
            retryItems.RootElement[0].GetProperty("relationship").GetProperty("relationshipId").GetGuid());
        Assert.Equal(item.GetProperty("id").GetGuid(), retryItems.RootElement[0].GetProperty("id").GetGuid());

        using var persistedResponse = await owner.GetAsync(
            $"/api/v1/retrieval-items/{item.GetProperty("id").GetGuid()}");
        using var persistedItem = JsonDocument.Parse(await persistedResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, persistedResponse.StatusCode);
        Assert.Equal(
            relationshipId,
            persistedItem.RootElement.GetProperty("relationship").GetProperty("relationshipId").GetGuid());
        Assert.Equal(
            "Backpropagation adjusts weights.",
            persistedItem.RootElement.GetProperty("relationship").GetProperty("evidence").GetString());
    }

    [PostgresFact]
    public async Task GenerationLocksKnowledgeRowsUntilItsSnapshotIsCommitted()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var knowledge = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        var concepts = knowledge.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
        var acceptedConceptId = concepts.Single(concept => concept.GetProperty("name").GetString() == "Neural network")
            .GetProperty("id").GetGuid();
        var otherConceptId = concepts.Single(concept => concept.GetProperty("name").GetString() == "Backpropagation")
            .GetProperty("id").GetGuid();
        var relationshipId = knowledge.RootElement.GetProperty("relationships")[0].GetProperty("id").GetGuid();
        using var acceptConceptResponse = await owner.PostAsync(
            $"/api/v1/knowledge/concepts/{otherConceptId}/accept",
            null);
        using var acceptRelationshipResponse = await owner.PostAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}/accept",
            null);
        factory.RetrievalGenerator.GenerateConnection = true;

        await using var lockConnection = new NpgsqlConnection(factory.TestConnectionString);
        await lockConnection.OpenAsync();
        await using var lockTransaction = await lockConnection.BeginTransactionAsync();
        await using (var lockCommand = lockConnection.CreateCommand())
        {
            lockCommand.Transaction = lockTransaction;
            lockCommand.CommandText = "LOCK TABLE retrieval_items IN SHARE MODE";
            await lockCommand.ExecuteNonQueryAsync();
        }

        var generationTask = owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        await factory.WaitForBlockedQueryAsync("retrieval_items");
        var conceptCorrectionTask = owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{acceptedConceptId}",
            JsonContent("name", "Neural network corrected", "definition", "Corrected definition."));
        var relationshipCorrectionTask = owner.PatchAsync(
            $"/api/v1/knowledge/relationships/{relationshipId}",
            JsonContent("type", "DependsOn"));
        await factory.WaitForBlockedQueryAsync("knowledge_concepts");
        await factory.WaitForBlockedQueryAsync("knowledge_relationships");

        await lockTransaction.CommitAsync();
        using var generationResponse = await generationTask;
        using var conceptCorrectionResponse = await conceptCorrectionTask;
        using var relationshipCorrectionResponse = await relationshipCorrectionTask;
        using var generatedItems = JsonDocument.Parse(await generationResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, acceptConceptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, acceptRelationshipResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, generationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, conceptCorrectionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, relationshipCorrectionResponse.StatusCode);
        var generatedItem = Assert.Single(generatedItems.RootElement.EnumerateArray());
        Assert.Equal("Neural network uses Backpropagation.", generatedItem.GetProperty("referenceAnswer").GetString());
        Assert.Equal(relationshipId, generatedItem.GetProperty("relationship").GetProperty("relationshipId").GetGuid());
    }

    [PostgresFact]
    public async Task ApplicationGenerationIsRejectedWhenOnlyAGeneralExplanationIsApproved()
    {
        await using var factory = new KnowledgeApiFactory(includeGeneralExplanation: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var knowledge = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        var concept = knowledge.RootElement.GetProperty("concepts").EnumerateArray()
            .Single(candidate => candidate.GetProperty("reviewStatus").GetString() == "Accepted");
        Assert.Equal("Neural networks learn patterns.", concept.GetProperty("explanation").GetString());
        factory.RetrievalGenerator.GenerateApplication = true;

        using var generationResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var itemsResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        using var items = JsonDocument.Parse(await itemsResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, generationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, itemsResponse.StatusCode);
        Assert.Empty(items.RootElement.EnumerateArray());
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);
    }

    [PostgresFact]
    public async Task ApplicationEvidenceRequiresOwnerApprovalAndChangesTheGenerationSnapshot()
    {
        const string firstApplicationEvidence = "Neural networks classify examples with learned patterns.";
        const string correctedApplicationEvidence =
            "In supervised learning, a network adjusts weights to reduce prediction error.";
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        using var initialKnowledge = JsonDocument.Parse(await processResponse.Content.ReadAsStringAsync());
        var concept = initialKnowledge.RootElement.GetProperty("concepts").EnumerateArray()
            .Single(candidate => candidate.GetProperty("name").GetString() == "Neural network");
        var conceptId = concept.GetProperty("id").GetGuid();
        var definition = concept.GetProperty("definition").GetString()!;

        using var correctionResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            ConceptCorrectionContent("Neural network", definition, null, firstApplicationEvidence));
        using var correctionWithoutEvidenceResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            ConceptCorrectionWithoutEvidenceContent("Neural network revised", definition, null));
        using var invalidCorrectionResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            ConceptCorrectionContent("Neural network", definition, null, "an excerpt that is not in the source"));
        using var missingConceptResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{Guid.NewGuid()}",
            ConceptCorrectionContent("Concept", definition, null, firstApplicationEvidence));

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var crossUserCorrection = await otherUser.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            ConceptCorrectionContent("Neural network", definition, null, firstApplicationEvidence));
        factory.RetrievalGenerator.GenerateApplication = true;
        using var beforeAcceptanceGeneration = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        using var itemsBeforeAcceptanceResponse = await owner.GetAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items");
        using var itemsBeforeAcceptance = JsonDocument.Parse(
            await itemsBeforeAcceptanceResponse.Content.ReadAsStringAsync());

        using var firstKnowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var firstKnowledge = JsonDocument.Parse(await firstKnowledgeResponse.Content.ReadAsStringAsync());
        var correctedConcept = FindById(firstKnowledge.RootElement.GetProperty("concepts"), conceptId);
        var firstReviewEvent = firstKnowledge.RootElement.GetProperty("reviewHistory").EnumerateArray()
            .Last(reviewEvent => reviewEvent.GetProperty("action").GetString() == "Correct");
        using var oldValue = JsonDocument.Parse(firstReviewEvent.GetProperty("oldValue").GetString()!);
        using var newValue = JsonDocument.Parse(firstReviewEvent.GetProperty("newValue").GetString()!);

        Assert.Equal(HttpStatusCode.NoContent, correctionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, correctionWithoutEvidenceResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCorrectionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingConceptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserCorrection.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, beforeAcceptanceGeneration.StatusCode);
        Assert.Equal(HttpStatusCode.OK, itemsBeforeAcceptanceResponse.StatusCode);
        Assert.Empty(itemsBeforeAcceptance.RootElement.EnumerateArray());
        Assert.Equal(firstApplicationEvidence, oldValue.RootElement.GetProperty("ApplicationEvidence").GetString());
        Assert.Equal(firstApplicationEvidence, newValue.RootElement.GetProperty("ApplicationEvidence").GetString());
        Assert.Equal(firstApplicationEvidence, correctedConcept.GetProperty("applicationEvidence").GetString());
        Assert.Equal("Neural network revised", correctedConcept.GetProperty("name").GetString());
        Assert.Equal("NeedsReview", correctedConcept.GetProperty("reviewStatus").GetString());
        Assert.Equal("User", firstReviewEvent.GetProperty("actor").GetString());
        Assert.Equal("owner", firstReviewEvent.GetProperty("userId").GetString());
        Assert.Equal(4, firstKnowledge.RootElement.GetProperty("reviewHistory").GetArrayLength());

        using var acceptResponse = await owner.PostAsync($"/api/v1/knowledge/concepts/{conceptId}/accept", null);
        using var firstGenerationResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        using var firstItems = JsonDocument.Parse(await firstGenerationResponse.Content.ReadAsStringAsync());
        using var retryResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var retryItems = JsonDocument.Parse(await retryResponse.Content.ReadAsStringAsync());
        var firstItem = Assert.Single(firstItems.RootElement.EnumerateArray());
        var firstItemId = firstItem.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, acceptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstGenerationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);
        Assert.Equal(firstApplicationEvidence, factory.RetrievalGenerator.LastApplicationEvidence);
        Assert.Contains(firstApplicationEvidence, firstItem.GetProperty("prompt").GetString(), StringComparison.Ordinal);
        Assert.Contains(firstApplicationEvidence, firstItem.GetProperty("referenceAnswer").GetString(), StringComparison.Ordinal);
        Assert.Contains(firstApplicationEvidence, firstItem.GetProperty("evaluationRubric").GetString(), StringComparison.Ordinal);
        Assert.Equal(firstItemId, retryItems.RootElement[0].GetProperty("id").GetGuid());

        using var changedEvidenceResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            ConceptCorrectionContent("Neural network", definition, null, correctedApplicationEvidence));
        using var reacceptResponse = await owner.PostAsync(
            $"/api/v1/knowledge/concepts/{conceptId}/accept",
            null);
        using var changedGenerationResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        using var changedItems = JsonDocument.Parse(await changedGenerationResponse.Content.ReadAsStringAsync());
        var changedItem = Assert.Single(changedItems.RootElement.EnumerateArray());

        Assert.Equal(HttpStatusCode.NoContent, changedEvidenceResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, reacceptResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, changedGenerationResponse.StatusCode);
        Assert.Equal(2, factory.RetrievalGenerator.CallCount);
        Assert.Equal(correctedApplicationEvidence, factory.RetrievalGenerator.LastApplicationEvidence);
        Assert.NotEqual(firstItemId, changedItem.GetProperty("id").GetGuid());
        Assert.Contains(
            correctedApplicationEvidence,
            changedItem.GetProperty("referenceAnswer").GetString(),
            StringComparison.Ordinal);

        using var clearEvidenceResponse = await owner.PatchAsync(
            $"/api/v1/knowledge/concepts/{conceptId}",
            ConceptCorrectionContent("Neural network", definition, null, null));
        using var clearedKnowledgeResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var clearedKnowledge = JsonDocument.Parse(await clearedKnowledgeResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, clearEvidenceResponse.StatusCode);
        Assert.Null(FindById(clearedKnowledge.RootElement.GetProperty("concepts"), conceptId)
            .GetProperty("applicationEvidence").GetString());

        using var sourcesResponse = await owner.GetAsync("/api/v1/sources");
        using var sources = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        Assert.Equal(OriginalText, sources.RootElement.GetProperty("items")[0].GetProperty("originalText").GetString());
    }

    [PostgresFact]
    public async Task DailyReviewSelectionPersistsResumesAndHidesSessionsFromOtherUsers()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var createdAt = DateTimeOffset.UtcNow.AddDays(-2);
        var seeded = await SeedReviewItemsAsync(
            factory,
            "owner",
            createdAt,
            [
                new(SchedulingCardState.Review, createdAt.AddDays(1), createdAt, RetrievalExerciseType.Recall),
                new(SchedulingCardState.New, createdAt, null, RetrievalExerciseType.Explanation)
            ]);

        using var startResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        using var retryResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var retry = JsonDocument.Parse(await retryResponse.Content.ReadAsStringAsync());
        using var currentResponse = await owner.GetAsync($"/api/v1/review-sessions/{sessionId}");
        using var current = JsonDocument.Parse(await currentResponse.Content.ReadAsStringAsync());

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var crossUserResponse = await otherUser.GetAsync($"/api/v1/review-sessions/{sessionId}");
        using var unknownResponse = await owner.GetAsync($"/api/v1/review-sessions/{Guid.NewGuid()}");
        using var otherStartResponse = await otherUser.PostAsync("/api/v1/review-sessions/daily", null);

        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentResponse.StatusCode);
        Assert.Equal(sessionId, retry.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(sessionId, current.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(seeded[0], started.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());
        Assert.Equal(2, started.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());
        Assert.False(started.RootElement.GetProperty("currentItem").GetProperty("isNew").GetBoolean());
        Assert.False(started.RootElement.TryGetProperty("referenceAnswer", out _));
        Assert.Equal(HttpStatusCode.NotFound, crossUserResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, otherStartResponse.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var state = await dbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(record => record.RetrievalItemId == seeded[0]);
        var persistedItem = await dbContext.RetrievalItems
            .Include(item => item.ConceptLinks)
            .SingleAsync(item => item.Id == seeded[0]);
        var persistedSource = await dbContext.LearningSources.SingleAsync();
        AssertTimeEqualToPostgresPrecision(createdAt.AddDays(1), state.Due);
        AssertTimeEqualToPostgresPrecision(createdAt, state.LastReview!.Value);
        Assert.Equal("Question 0?", persistedItem.Prompt);
        Assert.Equal("Original source excerpt.", Assert.Single(persistedItem.ConceptLinks).Evidence);
        Assert.Equal("Original source excerpt.", persistedSource.OriginalContent);
    }

    [PostgresFact]
    public async Task ConcurrentSessionStartsResumeSelectionAndRespectTheDailyNewItemLimit()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var createdAt = DateTimeOffset.UtcNow.AddDays(-2);
        await SeedReviewItemsAsync(
            factory,
            "owner",
            createdAt,
            Enumerable.Range(0, 3)
                .Select(index => new SeededReviewItem(
                    SchedulingCardState.New,
                    createdAt,
                    null,
                    (RetrievalExerciseType)(index % 3)))
                .ToArray());

        using var firstStartResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var firstStart = JsonDocument.Parse(await firstStartResponse.Content.ReadAsStringAsync());
        var firstSessionId = firstStart.RootElement.GetProperty("id").GetGuid();
        using var retryResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var retry = JsonDocument.Parse(await retryResponse.Content.ReadAsStringAsync());
        await CompleteSessionAsync(factory, firstSessionId);
        await SeedReviewItemsAsync(
            factory,
            "owner",
            createdAt,
            Enumerable.Range(0, 4)
                .Select(index => new SeededReviewItem(
                    SchedulingCardState.New,
                    createdAt,
                    null,
                    (RetrievalExerciseType)(index % 3)))
                .ToArray());

        var concurrentStarts = await Task.WhenAll(
            owner.PostAsync("/api/v1/review-sessions/daily", null),
            owner.PostAsync("/api/v1/review-sessions/daily", null));
        using var firstConcurrentResponse = concurrentStarts[0];
        using var secondConcurrentResponse = concurrentStarts[1];
        using var firstConcurrent = JsonDocument.Parse(await firstConcurrentResponse.Content.ReadAsStringAsync());
        using var secondConcurrent = JsonDocument.Parse(await secondConcurrentResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, firstStartResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(firstSessionId, retry.RootElement.GetProperty("id").GetGuid());
        Assert.All(concurrentStarts, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(
            firstConcurrent.RootElement.GetProperty("id").GetGuid(),
            secondConcurrent.RootElement.GetProperty("id").GetGuid());

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var sessions = await dbContext.ReviewSessions
            .Include(session => session.Items)
            .ToArrayAsync();
        Assert.Equal(2, sessions.Length);
        Assert.Equal(
            5,
            sessions.SelectMany(session => session.Items)
                .Where(item => item.IsNew)
                .Select(item => item.RetrievalItemId)
                .Distinct()
                .Count());
    }

    private static async Task<Guid[]> SeedReviewItemsAsync(
        KnowledgeApiFactory factory,
        string userId,
        DateTimeOffset createdAt,
        IReadOnlyList<SeededReviewItem> states)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var source = new LearningSource(userId, "Original source excerpt.");
        var concept = new KnowledgeConcept(
            userId,
            source.Id,
            "Concept",
            "A definition.",
            null,
            "Original source excerpt.",
            1,
            [],
            createdAt);
        var items = states.Select((seed, index) =>
        {
            var item = new RetrievalItem(
                userId,
                source.Id,
                $"Question {index}?",
                seed.ExerciseType,
                "A reference answer.",
                "A rubric.",
                new string('a', 64),
                index,
                [new RetrievalItemConcept(concept.Id, "Original source excerpt.")],
                createdAt);
            return (Item: item, State: RetrievalItemSchedulingStateRecord.From(
                item.Id,
                new SchedulingState(
                    item.Id,
                    seed.State,
                    null,
                    null,
                    null,
                    seed.Due,
                    seed.LastReview)));
        }).ToArray();

        dbContext.Add(source);
        dbContext.Add(concept);
        dbContext.AddRange(items.Select(pair => pair.Item));
        dbContext.AddRange(items.Select(pair => pair.State));
        await dbContext.SaveChangesAsync();
        return items.Select(pair => pair.Item.Id).ToArray();
    }

    private static async Task CompleteSessionAsync(KnowledgeApiFactory factory, Guid sessionId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var now = DateTimeOffset.UtcNow;
        var session = await dbContext.ReviewSessions
            .Include(reviewSession => reviewSession.Items)
            .SingleAsync(reviewSession => reviewSession.Id == sessionId);
        foreach (var item in session.Items.OrderBy(item => item.Order))
        {
            if (item.CompletedAt is null && session.CompletedAt is null)
            {
                if (string.IsNullOrWhiteSpace(item.Answer) || string.IsNullOrWhiteSpace(item.EvaluationJson))
                {
                    item.SetEvaluation("Completed answer", null, "{}");
                }

                session.CompleteCurrentItem(item, now);
            }
        }

        await dbContext.SaveChangesAsync();
    }

    private static void AssertTimeEqualToPostgresPrecision(DateTimeOffset expected, DateTimeOffset actual) =>
        Assert.Equal(expected.UtcDateTime.Ticks / 10, actual.UtcDateTime.Ticks / 10);

    private sealed record SeededReviewItem(
        SchedulingCardState State,
        DateTimeOffset Due,
        DateTimeOffset? LastReview,
        RetrievalExerciseType ExerciseType);

    [PostgresFact]
    public async Task InvalidRetrievalOutputIsRejectedBeforePersistence()
    {
        await using var factory = new KnowledgeApiFactory(invalidRetrievalOutput: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        using var createResponse = await owner.PostAsync("/api/v1/sources", JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);

        using var generationResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        using var itemsResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        using var items = JsonDocument.Parse(await itemsResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, generationResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, itemsResponse.StatusCode);
        Assert.Empty(items.RootElement.EnumerateArray());
    }

    [PostgresFact]
    public async Task ProviderFailureIsSanitizedAndDoesNotPersistRetrievalItems()
    {
        await using var factory = new KnowledgeApiFactory();
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        using var createResponse = await owner.PostAsync(
            "/api/v1/sources",
            JsonContent("originalText", OriginalText));
        using var created = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var sourceId = created.RootElement.GetProperty("id").GetGuid();
        using var processResponse = await owner.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        factory.RetrievalGenerator.FailWithProviderError = true;

        using var generationResponse = await owner.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            null);
        var error = await generationResponse.Content.ReadAsStringAsync();
        using var itemsResponse = await owner.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        using var items = JsonDocument.Parse(await itemsResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadGateway, generationResponse.StatusCode);
        Assert.DoesNotContain("private", error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("provider body", error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, itemsResponse.StatusCode);
        Assert.Empty(items.RootElement.EnumerateArray());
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

    private static StringContent JsonContent<T>(T value) =>
        new(JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8, "application/json");

    private static StringContent ConceptCorrectionContent(
        string name,
        string definition,
        string? explanation,
        string? applicationEvidence)
    {
        var content = JsonSerializer.Serialize(
            new { name, definition, explanation, applicationEvidence },
            JsonOptions);
        return new StringContent(content, Encoding.UTF8, "application/json");
    }

    private static StringContent ConceptCorrectionWithoutEvidenceContent(
        string name,
        string definition,
        string? explanation)
    {
        var content = JsonSerializer.Serialize(new { name, definition, explanation }, JsonOptions);
        return new StringContent(content, Encoding.UTF8, "application/json");
    }

    [PostgresFact]
    public async Task CaptureAndProcessSavesSourceInfersOmittedMetadataAndGeneratesRetrievalItems()
    {
        await using var factory = new KnowledgeApiFactory();
        factory.Processor.SuggestedSubject = "Machine Learning";
        factory.Processor.SuggestedTopic = "Neural Networks";
        factory.Processor.SuggestedTags = ["neural-networks", "backpropagation"];
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("capture-pipeline-user"));

        using var response = await client.PostAsync(
            "/api/v1/sources/capture-and-process",
            JsonContent("originalText", OriginalText));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.True(root.GetProperty("saved").GetBoolean());
        Assert.True(root.GetProperty("extracted").GetBoolean());
        Assert.False(root.GetProperty("aiUnavailable").GetBoolean());
        Assert.False(root.GetProperty("consentRequired").GetBoolean());
        Assert.Null(root.GetProperty("processingError").GetString());
        Assert.Equal(1, root.GetProperty("itemsGenerated").GetInt32());
        Assert.Equal(1, root.GetProperty("needsReviewCount").GetInt32());

        var sourceElement = root.GetProperty("source");
        var sourceId = sourceElement.GetProperty("id").GetGuid();
        Assert.Equal(OriginalText, sourceElement.GetProperty("originalText").GetString());
        Assert.Equal("Completed", sourceElement.GetProperty("processingStatus").GetString());
        Assert.Null(sourceElement.GetProperty("processingErrorCode").GetString());
        Assert.Equal("Machine Learning", sourceElement.GetProperty("subject").GetString());
        Assert.Equal("Neural Networks", sourceElement.GetProperty("topic").GetString());
        Assert.Equal(
            ["neural-networks", "backpropagation"],
            sourceElement.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());

        using var sourcesResponse = await client.GetAsync("/api/v1/sources");
        Assert.Equal(HttpStatusCode.OK, sourcesResponse.StatusCode);
        using var sourcesDoc = JsonDocument.Parse(await sourcesResponse.Content.ReadAsStringAsync());
        var listedSource = sourcesDoc.RootElement.GetProperty("items")[0];
        Assert.Equal("Completed", listedSource.GetProperty("processingStatus").GetString());
        Assert.Equal("Machine Learning", listedSource.GetProperty("subject").GetString());
        Assert.Equal("Neural Networks", listedSource.GetProperty("topic").GetString());

        using var itemsResponse = await client.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        Assert.Equal(HttpStatusCode.OK, itemsResponse.StatusCode);
        using var itemsDoc = JsonDocument.Parse(await itemsResponse.Content.ReadAsStringAsync());
        Assert.Single(itemsDoc.RootElement.EnumerateArray());
    }

    [PostgresFact]
    public async Task CaptureAndProcessPreservesUserSuppliedMetadata()
    {
        await using var factory = new KnowledgeApiFactory();
        factory.Processor.SuggestedSubject = "Inferred Subject";
        factory.Processor.SuggestedTopic = "Inferred Topic";
        factory.Processor.SuggestedTags = ["inferred-tag"];
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("user-metadata-owner"));

        using var response = await client.PostAsync(
            "/api/v1/sources/capture-and-process",
            JsonContent(new
            {
                originalText = OriginalText,
                subject = "Biology",
                topic = "Cells",
                tags = new[] { "bio" }
            }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var sourceElement = body.RootElement.GetProperty("source");
        Assert.Equal("Completed", sourceElement.GetProperty("processingStatus").GetString());
        Assert.Equal("Biology", sourceElement.GetProperty("subject").GetString());
        Assert.Equal("Cells", sourceElement.GetProperty("topic").GetString());
        Assert.Equal(
            ["bio"],
            sourceElement.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!).ToArray());
    }

    [PostgresFact]
    public async Task CaptureAndProcessPreservesSavedSourceWhenConsentMissingOrProviderUnavailableOrInvalid()
    {
        await using var consentFactory = new KnowledgeApiFactory(enforceProviderConsent: true);
        using var consentClient = await consentFactory.CreateDatabaseClientAsync();
        consentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            consentFactory.CreateToken("unconsented-capture-user"));

        using var unconsentedResponse = await consentClient.PostAsync(
            "/api/v1/sources/capture-and-process",
            JsonContent("originalText", OriginalText));
        Assert.Equal(HttpStatusCode.OK, unconsentedResponse.StatusCode);
        using var unconsentedBody = JsonDocument.Parse(await unconsentedResponse.Content.ReadAsStringAsync());
        Assert.True(unconsentedBody.RootElement.GetProperty("saved").GetBoolean());
        Assert.False(unconsentedBody.RootElement.GetProperty("extracted").GetBoolean());
        Assert.True(unconsentedBody.RootElement.GetProperty("consentRequired").GetBoolean());
        Assert.Equal(0, unconsentedBody.RootElement.GetProperty("itemsGenerated").GetInt32());
        Assert.Equal(0, consentFactory.Processor.CallCount);
        Assert.Equal("Pending", unconsentedBody.RootElement.GetProperty("source").GetProperty("processingStatus").GetString());
        Assert.Null(unconsentedBody.RootElement.GetProperty("source").GetProperty("processingErrorCode").GetString());

        await using var unavailableFactory = new KnowledgeApiFactory(replaceKnowledgeProcessor: false);
        using var unavailableClient = await unavailableFactory.CreateDatabaseClientAsync();
        unavailableClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            unavailableFactory.CreateToken("unavailable-capture-user"));

        using var unavailableResponse = await unavailableClient.PostAsync(
            "/api/v1/sources/capture-and-process",
            JsonContent("originalText", OriginalText));
        Assert.Equal(HttpStatusCode.OK, unavailableResponse.StatusCode);
        using var unavailableBody = JsonDocument.Parse(await unavailableResponse.Content.ReadAsStringAsync());
        Assert.True(unavailableBody.RootElement.GetProperty("saved").GetBoolean());
        Assert.False(unavailableBody.RootElement.GetProperty("extracted").GetBoolean());
        Assert.True(unavailableBody.RootElement.GetProperty("aiUnavailable").GetBoolean());
        Assert.Equal(0, unavailableBody.RootElement.GetProperty("itemsGenerated").GetInt32());
        Assert.Equal(OriginalText, unavailableBody.RootElement.GetProperty("source").GetProperty("originalText").GetString());
        Assert.Equal("Failed", unavailableBody.RootElement.GetProperty("source").GetProperty("processingStatus").GetString());
        Assert.Equal("processor_unavailable", unavailableBody.RootElement.GetProperty("source").GetProperty("processingErrorCode").GetString());

        await using var invalidFactory = new KnowledgeApiFactory(invalidOutput: true);
        using var invalidClient = await invalidFactory.CreateDatabaseClientAsync();
        invalidClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            invalidFactory.CreateToken("invalid-capture-user"));

        using var invalidResponse = await invalidClient.PostAsync(
            "/api/v1/sources/capture-and-process",
            JsonContent("originalText", OriginalText));
        Assert.Equal(HttpStatusCode.OK, invalidResponse.StatusCode);
        using var invalidBody = JsonDocument.Parse(await invalidResponse.Content.ReadAsStringAsync());
        Assert.True(invalidBody.RootElement.GetProperty("saved").GetBoolean());
        Assert.False(invalidBody.RootElement.GetProperty("extracted").GetBoolean());
        Assert.False(invalidBody.RootElement.GetProperty("aiUnavailable").GetBoolean());
        Assert.False(invalidBody.RootElement.GetProperty("consentRequired").GetBoolean());
        Assert.NotNull(invalidBody.RootElement.GetProperty("processingError").GetString());
        Assert.Equal("Failed", invalidBody.RootElement.GetProperty("source").GetProperty("processingStatus").GetString());
        Assert.Equal("invalid_extraction", invalidBody.RootElement.GetProperty("source").GetProperty("processingErrorCode").GetString());
    }

    [PostgresFact]
    public async Task CaptureAndProcessIsIdempotentOnReprocessAndSupportsRetryAfterConsent()
    {
        await using var factory = new KnowledgeApiFactory(enforceProviderConsent: true);
        factory.Processor.SuggestedSubject = "Computer Science";
        using var client = await factory.CreateDatabaseClientAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("idempotent-capture-user"));

        using var initialResponse = await client.PostAsync(
            "/api/v1/sources/capture-and-process",
            JsonContent("originalText", OriginalText));
        Assert.Equal(HttpStatusCode.OK, initialResponse.StatusCode);
        using var initialDoc = JsonDocument.Parse(await initialResponse.Content.ReadAsStringAsync());
        var sourceId = initialDoc.RootElement.GetProperty("source").GetProperty("id").GetGuid();
        Assert.True(initialDoc.RootElement.GetProperty("consentRequired").GetBoolean());
        Assert.Equal("Pending", initialDoc.RootElement.GetProperty("source").GetProperty("processingStatus").GetString());

        using var grantResponse = await client.PostAsync(
            "/api/v1/provider-consent",
            JsonContent(new
            {
                accepted = true,
                disclosureVersion = ProviderConsentService.CurrentDisclosureVersion
            }));
        Assert.Equal(HttpStatusCode.OK, grantResponse.StatusCode);

        using var retryProcessResponse = await client.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        Assert.Equal(HttpStatusCode.OK, retryProcessResponse.StatusCode);
        using var retryGenerateResponse = await client.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        Assert.Equal(HttpStatusCode.OK, retryGenerateResponse.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);

        using var duplicateProcessResponse = await client.PostAsync($"/api/v1/sources/{sourceId}/process", null);
        Assert.Equal(HttpStatusCode.OK, duplicateProcessResponse.StatusCode);
        using var duplicateGenerateResponse = await client.PostAsync($"/api/v1/sources/{sourceId}/retrieval-items", null);
        Assert.Equal(HttpStatusCode.OK, duplicateGenerateResponse.StatusCode);
        Assert.Equal(1, factory.Processor.CallCount);
        Assert.Equal(1, factory.RetrievalGenerator.CallCount);

        using var knowledgeResponse = await client.GetAsync($"/api/v1/sources/{sourceId}/knowledge");
        using var knowledgeDoc = JsonDocument.Parse(await knowledgeResponse.Content.ReadAsStringAsync());
        Assert.Equal(2, knowledgeDoc.RootElement.GetProperty("concepts").GetArrayLength());
        Assert.Single(knowledgeDoc.RootElement.GetProperty("relationships").EnumerateArray());

        using var itemsResponse = await client.GetAsync($"/api/v1/sources/{sourceId}/retrieval-items");
        using var itemsDoc = JsonDocument.Parse(await itemsResponse.Content.ReadAsStringAsync());
        Assert.Single(itemsDoc.RootElement.EnumerateArray());
    }

    private sealed class KnowledgeApiFactory(
        bool invalidOutput = false,
        bool blockFirstCall = false,
        bool invalidRetrievalOutput = false,
        bool includeGeneralExplanation = false,
        bool useFakeEvaluator = false,
        bool enforceProviderConsent = false,
        bool replaceKnowledgeProcessor = true,
        bool replaceRetrievalGenerator = true) : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private const string Issuer = "https://knowledge.example.test/auth/v1";
        private const string Audience = "authenticated";
        private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);
        private readonly string _adminConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        private string? _testConnectionString;
        private string? _schema;
        private readonly FakeKnowledgeProcessor _processor = new(invalidOutput, blockFirstCall, includeGeneralExplanation);
        private readonly FakeRetrievalItemGenerator _retrievalGenerator = new(invalidRetrievalOutput);

        public FakeKnowledgeProcessor Processor => _processor;

        public FakeRetrievalItemGenerator RetrievalGenerator => _retrievalGenerator;

        public string TestConnectionString => _testConnectionString
            ?? throw new InvalidOperationException("The PostgreSQL test schema has not been created.");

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

        public async Task WaitForBlockedQueryAsync(string queryFragment)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var connection = new NpgsqlConnection(TestConnectionString);
            await connection.OpenAsync(timeout.Token);
            while (true)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT EXISTS (
                        SELECT 1
                        FROM pg_stat_activity
                        WHERE datname = current_database()
                          AND wait_event_type = 'Lock'
                          AND POSITION(@queryFragment IN query) > 0
                    )
                    """;
                command.Parameters.AddWithValue("queryFragment", queryFragment);
                if ((bool)(await command.ExecuteScalarAsync(timeout.Token))!)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
            }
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

        public async Task ExpireProcessingLeaseAsync(Guid sourceId)
        {
            await using var connection = new NpgsqlConnection(_testConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE learning_sources
                SET "ProcessingLeaseExpiresAt" = @leaseExpiry
                WHERE "Id" = @sourceId
                """;
            command.Parameters.AddWithValue("leaseExpiry", DateTimeOffset.UtcNow.AddMinutes(-1));
            command.Parameters.AddWithValue("sourceId", sourceId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        public async Task MarkLegacyProcessingWithoutLeaseAsync(Guid sourceId)
        {
            await using var connection = new NpgsqlConnection(_testConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE learning_sources
                SET "ProcessingStatus" = 'Processing'
                WHERE "Id" = @sourceId
                """;
            command.Parameters.AddWithValue("sourceId", sourceId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Issuer", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("Authentication:SigningKey", Convert.ToBase64String(_signingKey));
            builder.UseSetting("ConnectionStrings:PersonalLearning", _testConnectionString);
            builder.ConfigureTestServices(services =>
            {
                if (!enforceProviderConsent)
                {
                    services.RemoveAll<IProviderConsentGate>();
                    services.AddSingleton<IProviderConsentGate, PermissiveProviderConsentGate>();
                }

                if (replaceKnowledgeProcessor)
                {
                    services.RemoveAll<IKnowledgeProcessor>();
                    services.AddSingleton<IKnowledgeProcessor>(_processor);
                }

                if (replaceRetrievalGenerator)
                {
                    services.RemoveAll<IRetrievalItemGenerator>();
                    services.AddSingleton<IRetrievalItemGenerator>(_retrievalGenerator);
                }

                if (useFakeEvaluator)
                {
                    services.RemoveAll<IAnswerEvaluator>();
                    services.AddSingleton<IAnswerEvaluator, FakeAnswerEvaluator>();
                }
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

    private sealed class FakeKnowledgeProcessor(
        bool invalidOutput,
        bool blockFirstCall,
        bool includeGeneralExplanation) : IKnowledgeProcessor
    {
        private int _callCount;
        private readonly TaskCompletionSource _firstCallStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseFirstCall = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int CallCount => _callCount;

        public string? SuggestedSubject { get; set; }

        public string? SuggestedTopic { get; set; }

        public IReadOnlyList<string>? SuggestedTags { get; set; }

        public Task FirstCallStarted => _firstCallStarted.Task;

        public void ReleaseFirstCall() => _releaseFirstCall.TrySetResult();

        public Task<KnowledgeExtractionContract> ExtractAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken)
        {
            var callCount = Interlocked.Increment(ref _callCount);
            return ExtractCoreAsync(request, cancellationToken, callCount);
        }

        private async Task<KnowledgeExtractionContract> ExtractCoreAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken,
            int callCount)
        {
            if (blockFirstCall && callCount == 1)
            {
                _firstCallStarted.TrySetResult();
                await _releaseFirstCall.Task.WaitAsync(cancellationToken);
            }

            var relationship = new ExtractedRelationship(
                "network",
                "backprop",
                KnowledgeRelationshipType.Uses,
                "Backpropagation adjusts weights.",
                0.99,
                []);
            return new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    new ExtractedConcept(
                        "network",
                        "Neural network",
                        "A neural network is a model that learns patterns.",
                        includeGeneralExplanation ? "Neural networks learn patterns." : null,
                        invalidOutput
                            ? "Fabricated evidence that is not present in the source."
                            : "A neural network is a model that learns patterns.",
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
                [relationship],
                SuggestedSubject,
                SuggestedTopic,
                SuggestedTags);
        }
    }

    private sealed class FakeRetrievalItemGenerator(bool invalidOutput) : IRetrievalItemGenerator
    {
        private int _callCount;

        public int CallCount => _callCount;

        public Guid[] LastConceptIds { get; private set; } = [];

        public bool GenerateConnection { get; set; }

        public bool GenerateApplication { get; set; }

        public string? LastApplicationEvidence { get; private set; }

        public bool FailWithProviderError { get; set; }

        public Task<RetrievalItemGenerationContract> GenerateAsync(
            RetrievalItemGenerationRequest request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            if (FailWithProviderError)
            {
                throw new RetrievalItemProviderException("synthetic_private_provider_body");
            }

            LastConceptIds = request.Concepts.Select(concept => concept.Id).ToArray();
            LastApplicationEvidence = request.Concepts[0].ApplicationEvidence;
            if (GenerateApplication)
            {
                return Task.FromResult(new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [
                        new GeneratedRetrievalItem("Application", [request.Concepts[0].Id])
                    ]));
            }

            if (GenerateConnection && request.Connections.Count > 0)
            {
                var connection = request.Connections[0];
                return Task.FromResult(new RetrievalItemGenerationContract(
                    RetrievalItemGenerationVersions.Current,
                    [
                        new GeneratedRetrievalItem(
                            "Connection",
                            [connection.FromConceptId, connection.ToConceptId],
                            connection.Id)
                    ]));
            }

            var concept = request.Concepts[0];
            return Task.FromResult(new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem(
                        "Recall",
                        [invalidOutput ? Guid.NewGuid() : concept.Id])
                ]));
        }
    }

    private sealed class FakeAnswerEvaluator : IAnswerEvaluator
    {
        public Task<AnswerEvaluationResult> EvaluateAsync(
            AnswerEvaluationInput input,
            CancellationToken cancellationToken)
        {
            var evidence = input.SourceEvidence[0];
            return Task.FromResult(new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                AnswerCorrectness.Correct,
                [],
                [],
                [evidence],
                evidence,
                SchedulingRating.Good,
                0.9,
                null,
                false,
                AnswerCompleteness.Complete,
                ConceptualUnderstanding.Demonstrated,
                AnswerRelevance.Relevant));
        }
    }
}
