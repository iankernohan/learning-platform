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
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private const string SourceText = "A neural network learns patterns from examples.";

    [PostgresFact]
    public async Task PreferencesUseDefaultsPersistPerOwnerAndRejectInvalidUpdatesAtomically()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        using var otherUser = factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));

        using var anonymous = await factory.CreateClient().GetAsync("/api/v1/review-preferences");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var defaultsResponse = await owner.GetAsync("/api/v1/review-preferences");
        using var defaults = JsonDocument.Parse(await defaultsResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, defaultsResponse.StatusCode);
        Assert.Equal(10, defaults.RootElement.GetProperty("targetDurationMinutes").GetInt32());
        Assert.Equal(20, defaults.RootElement.GetProperty("maximumDueItemsPerSession").GetInt32());
        Assert.Equal(5, defaults.RootElement.GetProperty("maximumNewItemsPerUtcDay").GetInt32());
        Assert.Equal(0.9, defaults.RootElement.GetProperty("desiredRetention").GetDouble());

        using var update = await owner.PutAsync(
            "/api/v1/review-preferences",
            JsonContent(new
            {
                targetDurationMinutes = 30,
                maximumDueItemsPerSession = 12,
                maximumNewItemsPerUtcDay = 3,
                desiredRetention = 0.8
            }));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var invalidUpdate = await owner.PutAsync(
            "/api/v1/review-preferences",
            JsonContent(new
            {
                targetDurationMinutes = 60,
                maximumDueItemsPerSession = 0,
                maximumNewItemsPerUtcDay = 1,
                desiredRetention = 0.85
            }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        using var nullUpdate = await owner.PutAsync(
            "/api/v1/review-preferences",
            JsonContent((object?)null));
        Assert.Equal(HttpStatusCode.BadRequest, nullUpdate.StatusCode);

        using var ownerRead = await owner.GetAsync("/api/v1/review-preferences");
        using var saved = JsonDocument.Parse(await ownerRead.Content.ReadAsStringAsync());
        Assert.Equal(30, saved.RootElement.GetProperty("targetDurationMinutes").GetInt32());
        Assert.Equal(12, saved.RootElement.GetProperty("maximumDueItemsPerSession").GetInt32());
        Assert.Equal(3, saved.RootElement.GetProperty("maximumNewItemsPerUtcDay").GetInt32());
        Assert.Equal(0.8, saved.RootElement.GetProperty("desiredRetention").GetDouble());

        using var otherRead = await otherUser.GetAsync("/api/v1/review-preferences");
        using var otherDefaults = JsonDocument.Parse(await otherRead.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, otherRead.StatusCode);
        Assert.Equal(10, otherDefaults.RootElement.GetProperty("targetDurationMinutes").GetInt32());
        Assert.Equal(20, otherDefaults.RootElement.GetProperty("maximumDueItemsPerSession").GetInt32());
        Assert.Equal(5, otherDefaults.RootElement.GetProperty("maximumNewItemsPerUtcDay").GetInt32());
        Assert.Equal(0.9, otherDefaults.RootElement.GetProperty("desiredRetention").GetDouble());

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var savedPreference = await dbContext.ReviewPreferences.SingleAsync();
        Assert.Equal("owner", savedPreference.UserId);
        Assert.Equal(30, savedPreference.TargetDurationMinutes);
    }

    [PostgresFact]
    public async Task ConfiguredRetentionIsReturnedAndUsedWhenPreferencesAreUnsaved()
    {
        await using var factory = new ReviewApiFactory(
            useUnavailableEvaluator: false,
            desiredRetention: 0.8);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemIds = await SeedItemsAsync(factory, "owner", count: 1);
        SchedulingState previousState;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            previousState = (await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == itemIds[0]))
                .ToSchedulingState();
        }

        using var preferencesResponse = await owner.GetAsync("/api/v1/review-preferences");
        using var preferences = JsonDocument.Parse(await preferencesResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, preferencesResponse.StatusCode);
        Assert.Equal(0.8, preferences.RootElement.GetProperty("desiredRetention").GetDouble());

        using var startedResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await startedResponse.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var current = started.RootElement.GetProperty("currentItem");
        var sessionItemId = current.GetProperty("sessionItemId").GetGuid();
        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A model learns patterns.");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);

        await using var resultScope = factory.Services.CreateAsyncScope();
        var resultDbContext = resultScope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var log = await resultDbContext.ReviewLogs.SingleAsync(record =>
            record.RetrievalItemId == itemIds[0]);
        var loggedState = JsonSerializer.Deserialize<SchedulingState>(log.SchedulingStateJson, JsonOptions);
        Assert.NotNull(loggedState);
        var expectedState = new FsrsSchedulingEngine().Review(
            previousState,
            SchedulingRating.Good,
            loggedState.LastReview!.Value,
            desiredRetention: 0.8);
        Assert.Equal(expectedState, loggedState);
        Assert.Empty(await resultDbContext.ReviewPreferences.ToArrayAsync());
    }

    [PostgresFact]
    public async Task ConsentIsRequiredForEvaluationAndWithdrawalBlocksTheNextAnswerWithoutLosingHistory()
    {
        await using var factory = new ReviewApiFactory(
            useUnavailableEvaluator: false,
            enforceProviderConsent: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        await SeedItemsAsync(factory, "owner", count: 2);

        using var startResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var firstItemId = started.RootElement.GetProperty("currentItem")
            .GetProperty("sessionItemId").GetGuid();
        using var blockedAnswer = await SubmitAsync(owner, sessionId, firstItemId, "A private answer.");
        Assert.Equal(HttpStatusCode.PreconditionRequired, blockedAnswer.StatusCode);
        Assert.Equal(0, factory.EvaluatorCallCount);

        using var grantResponse = await GrantProviderConsentAsync(owner);
        using var acceptedAnswer = await SubmitAsync(owner, sessionId, firstItemId, "A private answer.");
        Assert.Equal(HttpStatusCode.OK, grantResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, acceptedAnswer.StatusCode);
        Assert.Equal(1, factory.EvaluatorCallCount);
        using var confirmation = await ConfirmAsync(owner, sessionId, firstItemId, "Good");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);

        using var nextResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var nextSession = JsonDocument.Parse(await nextResponse.Content.ReadAsStringAsync());
        var nextItemId = nextSession.RootElement.GetProperty("currentItem")
            .GetProperty("sessionItemId").GetGuid();
        using var withdrawal = await owner.DeleteAsync("/api/v1/provider-consent");
        using var blockedNextAnswer = await SubmitAsync(
            owner,
            sessionId,
            nextItemId,
            "Another private answer.");
        using var historyResponse = await owner.GetAsync("/api/v1/review-sessions/history");
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, withdrawal.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, blockedNextAnswer.StatusCode);
        Assert.Equal(1, factory.EvaluatorCallCount);
        Assert.Single(history.RootElement.GetProperty("items").EnumerateArray());
    }

    [PostgresFact]
    public async Task MissingAnswerEvaluatorConfigurationFailsAfterConsentWithoutRecordingAnswer()
    {
        await using var factory = new ReviewApiFactory(
            useUnavailableEvaluator: true,
            enforceProviderConsent: true);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        await SeedItemsAsync(factory, "owner", count: 1);
        using var startResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await startResponse.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = started.RootElement.GetProperty("currentItem")
            .GetProperty("sessionItemId").GetGuid();

        using var consentResponse = await GrantProviderConsentAsync(owner);
        using var answerResponse = await SubmitAsync(owner, sessionId, sessionItemId, "Private answer.");
        using var historyResponse = await owner.GetAsync("/api/v1/review-sessions/history");
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, consentResponse.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, answerResponse.StatusCode);
        Assert.Empty(history.RootElement.GetProperty("items").EnumerateArray());
    }

    [PostgresFact]
    public async Task NewSessionsUsePreferenceLimitsWhileResumedSessionsAndReviewHistoryRemainStable()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemIds = await SeedItemsAsync(factory, "owner", count: 8);
        await SetDueItemsAsync(factory, itemIds.Take(4).ToArray());
        await UpdatePreferencesAsync(owner, targetDuration: 10, maximumDue: 2, maximumNew: 1, retention: 0.8);

        using var startedResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await startedResponse.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        Guid[] selectedRetrievalItemIds;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var items = await dbContext.ReviewSessionItems
                .AsNoTracking()
                .Where(item => item.SessionId == sessionId)
                .OrderBy(item => item.Order)
                .ToArrayAsync();
            Assert.Equal(3, items.Length);
            Assert.Equal(2, items.Count(item => !item.IsNew));
            Assert.Single(items, item => item.IsNew);
            selectedRetrievalItemIds = items.Select(item => item.RetrievalItemId).ToArray();
        }

        await UpdatePreferencesAsync(owner, targetDuration: 20, maximumDue: 4, maximumNew: 3, retention: 0.8);
        using var resumedResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var resumed = JsonDocument.Parse(await resumedResponse.Content.ReadAsStringAsync());
        Assert.Equal(sessionId, resumed.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            selectedRetrievalItemIds[0],
            resumed.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());

        SchedulingState previousState;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var firstItemId = selectedRetrievalItemIds[0];
            previousState = (await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == firstItemId))
                .ToSchedulingState();
        }

        foreach (var retrievalItemId in selectedRetrievalItemIds)
        {
            using var currentResponse = await owner.GetAsync($"/api/v1/review-sessions/{sessionId}");
            using var currentSession = JsonDocument.Parse(await currentResponse.Content.ReadAsStringAsync());
            var current = currentSession.RootElement.GetProperty("currentItem");
            var sessionItemId = current.GetProperty("sessionItemId").GetGuid();
            Assert.Equal(retrievalItemId, current.GetProperty("retrievalItemId").GetGuid());
            using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A model learns patterns.");
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
            Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        }

        await UpdatePreferencesAsync(owner, targetDuration: 20, maximumDue: 4, maximumNew: 3, retention: 0.85);
        using var nextResponse = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var next = JsonDocument.Parse(await nextResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, nextResponse.StatusCode);
        var nextSessionId = next.RootElement.GetProperty("id").GetGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var nextItems = await dbContext.ReviewSessionItems
                .AsNoTracking()
                .Where(item => item.SessionId == nextSessionId)
                .ToArrayAsync();
            Assert.Equal(2, nextItems.Count(item => item.IsNew));

            var updatedState = (await dbContext.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == selectedRetrievalItemIds[0]))
                .ToSchedulingState();
            var log = await dbContext.ReviewLogs.SingleAsync(log =>
                log.RetrievalItemId == selectedRetrievalItemIds[0]);
            var loggedState = JsonSerializer.Deserialize<SchedulingState>(log.SchedulingStateJson, JsonOptions);
            Assert.NotNull(loggedState);
            var expected = new FsrsSchedulingEngine().Review(
                previousState,
                SchedulingRating.Good,
                loggedState.LastReview!.Value,
                desiredRetention: 0.8);
            Assert.Equal(expected, loggedState);
            Assert.Equal(loggedState.State, updatedState.State);
            Assert.Equal(loggedState.Stability, updatedState.Stability);
            Assert.Equal(loggedState.Difficulty, updatedState.Difficulty);
            Assert.InRange(
                (loggedState.Due - updatedState.Due).Duration(),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(1));
            Assert.NotEqual(
                new FsrsSchedulingEngine().Review(
                    previousState,
                    SchedulingRating.Good,
                    log.ReviewedAt,
                    desiredRetention: 0.85).Due,
                expected.Due);
            Assert.Equal("Good", log.ConfirmedRating);
            Assert.Equal(3, await dbContext.ReviewLogs.CountAsync());
        }
    }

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
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.False(started.RootElement.TryGetProperty("a2ui", out _));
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
        Assert.Equal("Correct", evaluation.GetProperty("correctness").GetString());
        Assert.Equal("Complete", evaluation.GetProperty("completeness").GetString());
        Assert.Equal("Demonstrated", evaluation.GetProperty("conceptualUnderstanding").GetString());
        Assert.Equal("Relevant", evaluation.GetProperty("relevance").GetString());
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
        using var crossUserConfirm = await ConfirmAsync(otherUser, sessionId, sessionItemId, "Good");
        using var crossUserHistory = await otherUser.GetAsync("/api/v1/review-sessions/history");
        using var crossUserHistoryBody = JsonDocument.Parse(await crossUserHistory.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, crossUserSession.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserAnswer.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserConfirm.StatusCode);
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
    public async Task GroundedFollowUpIsRenderedAndCanBeAnsweredBeforeConfirmation()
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

        using var followUp = await owner.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            JsonContent(new { sessionItemId, answer = "Follow-up answer", isFollowUp = true }));
        Assert.Equal(HttpStatusCode.OK, followUp.StatusCode);
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Hard");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
    }

    [PostgresFact]
    public async Task OptionalFollowUpCanBeSkippedToConfirmRatingDirectly()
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
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var skippedConfirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        Assert.Equal(HttpStatusCode.OK, skippedConfirmation.StatusCode);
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

    [PostgresFact]
    public async Task RetrievalItemEditingAndActivationAreOwnerScopedAndPreserveScheduleAndHistory()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemId = await SeedConnectedItemAsync(factory, "owner");

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var current = started.RootElement.GetProperty("currentItem");
        var sessionItemId = current.GetProperty("sessionItemId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Equal(itemId, current.GetProperty("retrievalItemId").GetGuid());
        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A neural network learns patterns.");
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);

        await using var beforeScope = factory.Services.CreateAsyncScope();
        var beforeDbContext = beforeScope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var itemBefore = await beforeDbContext.RetrievalItems
            .AsNoTracking()
            .Include(item => item.ConceptLinks)
            .SingleAsync(item => item.Id == itemId);
        var stateBefore = await beforeDbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(state => state.RetrievalItemId == itemId);
        var historyBefore = await beforeDbContext.ReviewLogs
            .AsNoTracking()
            .SingleAsync(log => log.RetrievalItemId == itemId);
        var expectedState = stateBefore.ToSchedulingState();

        using var update = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = "Explain how neural networks use patterns.",
                exerciseType = "Connection",
                referenceAnswer = "It learns patterns from examples.",
                evaluationRubric = "Credit an accurate explanation."
            }));
        using var invalidLength = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = new string('p', 2_001),
                exerciseType = "Connection",
                referenceAnswer = "Valid answer.",
                evaluationRubric = "Valid rubric."
            }));
        using var invalidType = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = "Invalid type update.",
                exerciseType = "Recall",
                referenceAnswer = "Valid answer.",
                evaluationRubric = "Valid rubric."
            }));
        using var missingText = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = "Invalid text update.",
                exerciseType = "Connection",
                referenceAnswer = " ",
                evaluationRubric = "Valid rubric."
            }));

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));
        using var crossUserUpdate = await otherUser.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = "Unauthorized.",
                exerciseType = "Recall",
                referenceAnswer = "Unauthorized.",
                evaluationRubric = "Unauthorized."
            }));
        using var crossUserDeactivate = await otherUser.PostAsync(
            $"/api/v1/retrieval-items/{itemId}/deactivate",
            null);
        using var missingUpdate = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{Guid.NewGuid()}",
            JsonContent(new
            {
                prompt = "Missing.",
                exerciseType = "Recall",
                referenceAnswer = "Missing.",
                evaluationRubric = "Missing."
            }));
        using var missingReactivate = await owner.PostAsync(
            $"/api/v1/retrieval-items/{Guid.NewGuid()}/reactivate",
            null);

        using var deactivate = await owner.PostAsync(
            $"/api/v1/retrieval-items/{itemId}/deactivate",
            null);
        using var inactiveResponse = await owner.GetAsync($"/api/v1/retrieval-items/{itemId}");
        using var inactive = JsonDocument.Parse(await inactiveResponse.Content.ReadAsStringAsync());
        using var reactivate = await owner.PostAsync(
            $"/api/v1/retrieval-items/{itemId}/reactivate",
            null);
        using var persistedResponse = await owner.GetAsync($"/api/v1/retrieval-items/{itemId}");
        using var persisted = JsonDocument.Parse(await persistedResponse.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidLength.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingText.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserUpdate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUserDeactivate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingUpdate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingReactivate.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, inactiveResponse.StatusCode);
        Assert.False(inactive.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, reactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, persistedResponse.StatusCode);
        Assert.Equal("Explain how neural networks use patterns.", persisted.RootElement.GetProperty("prompt").GetString());
        Assert.Equal("Connection", persisted.RootElement.GetProperty("exerciseType").GetString());
        Assert.Equal("It learns patterns from examples.", persisted.RootElement.GetProperty("referenceAnswer").GetString());
        Assert.Equal("Credit an accurate explanation.", persisted.RootElement.GetProperty("evaluationRubric").GetString());
        Assert.True(persisted.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal(itemBefore.Id, persisted.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(itemBefore.SourceId, persisted.RootElement.GetProperty("sourceId").GetGuid());
        Assert.Equal(itemBefore.CreatedAt, persisted.RootElement.GetProperty("createdAt").GetDateTimeOffset());
        var persistedConcepts = persisted.RootElement.GetProperty("concepts").EnumerateArray().ToArray();
        Assert.Equal(itemBefore.ConceptLinks.Count, persistedConcepts.Length);
        Assert.Equal(
            itemBefore.ConceptLinks.Select(link => link.ConceptId).Order(),
            persistedConcepts.Select(link => link.GetProperty("conceptId").GetGuid()).Order());
        Assert.Equal(
            itemBefore.ConceptLinks.Select(link => link.Evidence).Order(),
            persistedConcepts.Select(link => link.GetProperty("evidence").GetString()).Order());
        Assert.Equal(
            itemBefore.RelationshipId,
            persisted.RootElement.GetProperty("relationship").GetProperty("relationshipId").GetGuid());
        Assert.Equal(
            itemBefore.RelationshipEvidence,
            persisted.RootElement.GetProperty("relationship").GetProperty("evidence").GetString());

        await using var afterScope = factory.Services.CreateAsyncScope();
        var afterDbContext = afterScope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var itemAfter = await afterDbContext.RetrievalItems
            .AsNoTracking()
            .Include(item => item.ConceptLinks)
            .SingleAsync(item => item.Id == itemId);
        var stateAfter = await afterDbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(state => state.RetrievalItemId == itemId);
        var historyAfter = await afterDbContext.ReviewLogs
            .AsNoTracking()
            .SingleAsync(log => log.RetrievalItemId == itemId);
        Assert.Equal(expectedState, stateAfter.ToSchedulingState());
        Assert.Equal(itemBefore.KnowledgeFingerprint, itemAfter.KnowledgeFingerprint);
        Assert.Equal(itemBefore.GenerationOrdinal, itemAfter.GenerationOrdinal);
        Assert.Equal(itemBefore.RelationshipId, itemAfter.RelationshipId);
        Assert.Equal(itemBefore.RelationshipEvidence, itemAfter.RelationshipEvidence);
        Assert.Equal(
            itemBefore.ConceptLinks.Select(link => link.ConceptId).Order(),
            itemAfter.ConceptLinks.Select(link => link.ConceptId).Order());
        Assert.Equal(
            itemBefore.ConceptLinks.Select(link => link.Evidence).Order(),
            itemAfter.ConceptLinks.Select(link => link.Evidence).Order());
        Assert.Equal(historyBefore.Id, historyAfter.Id);
        Assert.Equal(historyBefore.Prompt, historyAfter.Prompt);
        Assert.Equal(historyBefore.ExerciseType, historyAfter.ExerciseType);
        Assert.Equal(historyBefore.Answer, historyAfter.Answer);
        Assert.Equal(historyBefore.EvaluationJson, historyAfter.EvaluationJson);
        Assert.Equal(historyBefore.SchedulingStateJson, historyAfter.SchedulingStateJson);
    }

    [PostgresFact]
    public async Task InactiveItemsAreNotSelectedAndReactivatedNewItemsRemainEligible()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemIds = await SeedItemsAsync(factory, "owner", count: 2);

        using var deactivate = await owner.PostAsync(
            $"/api/v1/retrieval-items/{itemIds[0]}/deactivate",
            null);
        using var firstStart = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var firstSession = JsonDocument.Parse(await firstStart.Content.ReadAsStringAsync());
        var firstCurrentItem = firstSession.RootElement.GetProperty("currentItem");
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstStart.StatusCode);
        Assert.Equal(1, firstSession.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());
        Assert.Equal(itemIds[1], firstCurrentItem.GetProperty("retrievalItemId").GetGuid());

        var sessionId = firstSession.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = firstCurrentItem.GetProperty("sessionItemId").GetGuid();
        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A neural network learns patterns.");
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        using var reactivate = await owner.PostAsync(
            $"/api/v1/retrieval-items/{itemIds[0]}/reactivate",
            null);
        using var secondStart = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var secondSession = JsonDocument.Parse(await secondStart.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, reactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondStart.StatusCode);
        Assert.Equal(1, secondSession.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());
        Assert.Equal(
            itemIds[0],
            secondSession.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());
    }

    [PostgresFact]
    public async Task EditingOrDeactivatingAnItemInAnUnfinishedSessionConflictsUntilSessionCompletion()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var itemId = Assert.Single(await SeedItemsAsync(factory, "owner", count: 1));

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var current = started.RootElement.GetProperty("currentItem");
        var sessionItemId = current.GetProperty("sessionItemId").GetGuid();
        using var updateDuringSession = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = "Changed while reviewing.",
                exerciseType = "Explanation",
                referenceAnswer = "Changed answer.",
                evaluationRubric = "Changed rubric."
            }));
        using var deactivateDuringSession = await owner.PostAsync(
            $"/api/v1/retrieval-items/{itemId}/deactivate",
            null);
        var conflictDetail = await updateDuringSession.Content.ReadAsStringAsync();
        using var getDuringSession = await owner.GetAsync($"/api/v1/retrieval-items/{itemId}");
        using var unchanged = JsonDocument.Parse(await getDuringSession.Content.ReadAsStringAsync());
        using var resume = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var resumed = JsonDocument.Parse(await resume.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Conflict, updateDuringSession.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, deactivateDuringSession.StatusCode);
        Assert.Contains("unfinished review session", conflictDetail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, getDuringSession.StatusCode);
        Assert.Equal("Question 0?", unchanged.RootElement.GetProperty("prompt").GetString());
        Assert.True(unchanged.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, resume.StatusCode);
        Assert.Equal(sessionId, resumed.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            sessionItemId,
            resumed.RootElement.GetProperty("currentItem").GetProperty("sessionItemId").GetGuid());
        Assert.Equal(
            "Question 0?",
            resumed.RootElement.GetProperty("currentItem").GetProperty("prompt").GetString());

        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A neural network learns patterns.");
        using var confirmation = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        using var updateAfterSession = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{itemId}",
            JsonContent(new
            {
                prompt = "Updated after review.",
                exerciseType = "Explanation",
                referenceAnswer = "Updated answer.",
                evaluationRubric = "Updated rubric."
            }));
        using var deactivateAfterSession = await owner.PostAsync(
            $"/api/v1/retrieval-items/{itemId}/deactivate",
            null);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, updateAfterSession.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deactivateAfterSession.StatusCode);
    }

    [PostgresFact]
    public async Task ExerciseTypeMustMatchExistingRelationshipProvenance()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        var unconnectedItemId = Assert.Single(await SeedItemsAsync(factory, "owner", count: 1));
        var connectedItemId = await SeedConnectedItemAsync(factory, "owner");

        using var addRelationshipToUnconnected = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{unconnectedItemId}",
            JsonContent(new
            {
                prompt = "Invalid connection item.",
                exerciseType = "Connection",
                referenceAnswer = "Answer.",
                evaluationRubric = "Rubric."
            }));
        using var removeRelationshipFromConnected = await owner.PatchAsync(
            $"/api/v1/retrieval-items/{connectedItemId}",
            JsonContent(new
            {
                prompt = "Invalid recall item.",
                exerciseType = "Recall",
                referenceAnswer = "Answer.",
                evaluationRubric = "Rubric."
            }));

        Assert.Equal(HttpStatusCode.BadRequest, addRelationshipToUnconnected.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, removeRelationshipFromConnected.StatusCode);
    }

    [PostgresFact]
    public async Task DueSummaryReturnsOwnerScopedTopicBreakdownAndRemainingBacklog()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        using var otherUser = factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("other-user"));

        using var anonymous = await factory.CreateClient().GetAsync("/api/v1/review-sessions/due");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var mitosis = await SeedConceptItemsAsync(factory, "owner", "Biology", "Cell Division", "Mitosis", count: 2);
        await SetDueItemsAsync(factory, mitosis.ItemIds);
        await SeedConceptItemsAsync(factory, "owner", "Physics", "Waves", "Optics", count: 1);
        var other = await SeedConceptItemsAsync(factory, "other-user", "Chemistry", "Bonding", "Covalent Bonds", count: 1);
        await SetDueItemsAsync(factory, other.ItemIds);

        await UpdatePreferencesAsync(owner, targetDuration: 1, maximumDue: 1, maximumNew: 0, retention: 0.9);

        using var cappedResponse = await owner.GetAsync("/api/v1/review-sessions/due");
        Assert.Equal(HttpStatusCode.OK, cappedResponse.StatusCode);
        using var cappedDoc = JsonDocument.Parse(await cappedResponse.Content.ReadAsStringAsync());
        var cappedRoot = cappedDoc.RootElement;
        Assert.Equal(2, cappedRoot.GetProperty("totalDueCount").GetInt32());
        Assert.Equal(2, cappedRoot.GetProperty("overdueCount").GetInt32());
        Assert.Equal(0, cappedRoot.GetProperty("newCount").GetInt32());
        Assert.Equal(1, cappedRoot.GetProperty("cappedNewCount").GetInt32());
        Assert.Equal(1, cappedRoot.GetProperty("estimatedSessionLimit").GetInt32());
        Assert.Equal(1, cappedRoot.GetProperty("remainingBacklogCount").GetInt32());
        var cappedTopic = Assert.Single(cappedRoot.GetProperty("topics").EnumerateArray());
        Assert.Equal(mitosis.ConceptId, cappedTopic.GetProperty("conceptId").GetGuid());

        await UpdatePreferencesAsync(owner, targetDuration: 1, maximumDue: 1, maximumNew: 1, retention: 0.9);

        using var ownerResponse = await owner.GetAsync("/api/v1/review-sessions/due");
        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        using var ownerDoc = JsonDocument.Parse(await ownerResponse.Content.ReadAsStringAsync());
        var root = ownerDoc.RootElement;
        Assert.Equal(3, root.GetProperty("totalDueCount").GetInt32());
        Assert.Equal(2, root.GetProperty("overdueCount").GetInt32());
        Assert.Equal(1, root.GetProperty("newCount").GetInt32());
        Assert.Equal(0, root.GetProperty("cappedNewCount").GetInt32());
        Assert.Equal(2, root.GetProperty("estimatedSessionLimit").GetInt32());
        Assert.Equal(1, root.GetProperty("remainingBacklogCount").GetInt32());

        var topics = root.GetProperty("topics").EnumerateArray().ToArray();
        Assert.Equal(2, topics.Length);
        var mitosisTopic = Assert.Single(topics, t => t.GetProperty("conceptId").GetGuid() == mitosis.ConceptId);
        Assert.Equal("Mitosis", mitosisTopic.GetProperty("conceptName").GetString());
        Assert.Equal("Biology", mitosisTopic.GetProperty("subject").GetString());
        Assert.Equal("Cell Division", mitosisTopic.GetProperty("topic").GetString());
        Assert.Equal(2, mitosisTopic.GetProperty("dueCount").GetInt32());
        Assert.Equal(2, mitosisTopic.GetProperty("overdueCount").GetInt32());
        Assert.Equal(0, mitosisTopic.GetProperty("newCount").GetInt32());
        Assert.True(mitosisTopic.GetProperty("lowestRetrievability").GetDouble() < 1.0);

        var opticsTopic = Assert.Single(topics, t => t.GetProperty("conceptName").GetString() == "Optics");
        Assert.Equal(JsonValueKind.Null, opticsTopic.GetProperty("lowestRetrievability").ValueKind);

        using var otherResponse = await otherUser.GetAsync("/api/v1/review-sessions/due");
        Assert.Equal(HttpStatusCode.OK, otherResponse.StatusCode);
        using var otherDoc = JsonDocument.Parse(await otherResponse.Content.ReadAsStringAsync());
        var otherTopics = otherDoc.RootElement.GetProperty("topics").EnumerateArray().ToArray();
        var otherTopic = Assert.Single(otherTopics);
        Assert.Equal(other.ConceptId, otherTopic.GetProperty("conceptId").GetGuid());
        Assert.Equal("Covalent Bonds", otherTopic.GetProperty("conceptName").GetString());
    }

    [PostgresFact]
    public async Task DailySessionSupportsConceptFilterAndRejectsInvalidConceptId()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken("owner"));

        var conceptA = await SeedConceptItemsAsync(factory, "owner", "Biology", "Genetics", "DNA", count: 2);
        var conceptB = await SeedConceptItemsAsync(factory, "owner", "Physics", "Mechanics", "Momentum", count: 2);
        var otherConcept = await SeedConceptItemsAsync(factory, "other-user", "Chemistry", "Acids", "pH", count: 1);

        using var invalidResponse = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { conceptId = Guid.Empty }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);

        using var otherUserConceptResponse = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { conceptId = otherConcept.ConceptId }));
        Assert.Equal(HttpStatusCode.NoContent, otherUserConceptResponse.StatusCode);

        using var focusedResponse = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { conceptId = conceptA.ConceptId }));
        Assert.Equal(HttpStatusCode.OK, focusedResponse.StatusCode);
        using var focusedDoc = JsonDocument.Parse(await focusedResponse.Content.ReadAsStringAsync());
        Assert.Equal(2, focusedDoc.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());
        var firstItemId = focusedDoc.RootElement
            .GetProperty("currentItem")
            .GetProperty("retrievalItemId")
            .GetGuid();
        Assert.Contains(firstItemId, conceptA.ItemIds);
        Assert.DoesNotContain(firstItemId, conceptB.ItemIds);
    }

    [PostgresFact]
    public async Task EndSessionIsOwnerScopedIdempotentAndLeavesUncompletedItemsDue()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        using var otherUser = factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));
        otherUser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("other-user"));

        var itemIds = await SeedItemsAsync(factory, "owner", count: 2);

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var firstCurrent = started.RootElement.GetProperty("currentItem");
        var firstSessionItemId = firstCurrent.GetProperty("sessionItemId").GetGuid();
        var completedItemId = firstCurrent.GetProperty("retrievalItemId").GetGuid();
        var uncompletedItemId = itemIds.Single(id => id != completedItemId);

        using var answer = await SubmitAsync(owner, sessionId, firstSessionItemId, "A neural network learns patterns.");
        using var confirm = await ConfirmAsync(owner, sessionId, firstSessionItemId, "Good");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        SchedulingState uncompletedStateBefore;
        await using (var beforeScope = factory.Services.CreateAsyncScope())
        {
            var db = beforeScope.ServiceProvider.GetRequiredService<LearningDbContext>();
            uncompletedStateBefore = (await db.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == uncompletedItemId))
                .ToSchedulingState();
        }

        using var crossUserEnd = await otherUser.PostAsync($"/api/v1/review-sessions/{sessionId}/end", null);
        using var missingEnd = await owner.PostAsync($"/api/v1/review-sessions/{Guid.NewGuid()}/end", null);
        Assert.Equal(HttpStatusCode.NotFound, crossUserEnd.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingEnd.StatusCode);

        using var endResponse = await owner.PostAsync($"/api/v1/review-sessions/{sessionId}/end", null);
        using var ended = JsonDocument.Parse(await endResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, endResponse.StatusCode);
        var completedAt = ended.RootElement.GetProperty("completedAt").GetDateTimeOffset();
        Assert.Equal(JsonValueKind.Null, ended.RootElement.GetProperty("currentItem").ValueKind);
        Assert.Equal(1, ended.RootElement.GetProperty("progress").GetProperty("completedItems").GetInt32());
        Assert.Equal(2, ended.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());

        using var repeatEndResponse = await owner.PostAsync($"/api/v1/review-sessions/{sessionId}/end", null);
        using var repeatEnded = JsonDocument.Parse(await repeatEndResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, repeatEndResponse.StatusCode);
        Assert.InRange(
            (completedAt - repeatEnded.RootElement.GetProperty("completedAt").GetDateTimeOffset()).Duration(),
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(1));

        await using (var afterScope = factory.Services.CreateAsyncScope())
        {
            var db = afterScope.ServiceProvider.GetRequiredService<LearningDbContext>();
            var uncompletedStateAfter = (await db.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == uncompletedItemId))
                .ToSchedulingState();
            Assert.Equal(uncompletedStateBefore, uncompletedStateAfter);
        }

        using var nextStart = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var nextSession = JsonDocument.Parse(await nextStart.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, nextStart.StatusCode);
        Assert.NotEqual(sessionId, nextSession.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(
            uncompletedItemId,
            nextSession.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());
    }

    [PostgresFact]
    public async Task FreshNewItemsRespect24HourDelayUnlessIncludeEarlyNewIsTrue()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        var utcNow = DateTimeOffset.UtcNow;
        var now = utcNow.AddTicks(-(utcNow.Ticks % 10));
        var fresh = await SeedConceptItemsAsync(
            factory,
            "owner",
            "Physics",
            "Thermodynamics",
            "Entropy",
            count: 1,
            createdAt: now);
        await SeedConceptItemsAsync(
            factory,
            "owner",
            "Physics",
            "Thermodynamics",
            "InactiveFuture",
            count: 1,
            createdAt: now.AddHours(-23),
            isActive: false);
        await SeedConceptItemsAsync(
            factory,
            "other-user",
            "Chemistry",
            "Bonding",
            "OtherFuture",
            count: 1,
            createdAt: now.AddHours(-22));

        using var dueResponse = await owner.GetAsync("/api/v1/review-sessions/due");
        using var dueDoc = JsonDocument.Parse(await dueResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, dueResponse.StatusCode);
        Assert.Equal(0, dueDoc.RootElement.GetProperty("totalDueCount").GetInt32());
        Assert.Equal(0, dueDoc.RootElement.GetProperty("overdueCount").GetInt32());
        Assert.Equal(0, dueDoc.RootElement.GetProperty("newCount").GetInt32());
        Assert.Equal(1, dueDoc.RootElement.GetProperty("upcomingNewCount").GetInt32());
        Assert.Equal(now.AddHours(24), dueDoc.RootElement.GetProperty("nextDueAt").GetDateTimeOffset());
        Assert.Empty(dueDoc.RootElement.GetProperty("topics").EnumerateArray());

        using var normalStart = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        Assert.Equal(HttpStatusCode.NoContent, normalStart.StatusCode);

        using var earlyStart = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { includeEarlyNew = true }));
        using var earlyDoc = JsonDocument.Parse(await earlyStart.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, earlyStart.StatusCode);
        var sessionId = earlyDoc.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(
            fresh.ItemIds[0],
            earlyDoc.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());

        using var earlyResume = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { includeEarlyNew = true }));
        using var earlyResumedDoc = JsonDocument.Parse(await earlyResume.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, earlyResume.StatusCode);
        Assert.Equal(sessionId, earlyResumedDoc.RootElement.GetProperty("id").GetGuid());
    }

    [PostgresFact]
    public async Task TopicLaunchWithConceptIdEndsMismatchedUnfinishedSessionAndPreservesUncompletedItemsDue()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        var conceptA = await SeedConceptItemsAsync(factory, "owner", "Biology", "Genetics", "DNA", count: 1);
        var conceptB = await SeedConceptItemsAsync(factory, "owner", "Physics", "Mechanics", "Momentum", count: 1);
        var emptyConceptId = Guid.NewGuid();
        await SetDueItemsAsync(factory, [.. conceptA.ItemIds, .. conceptB.ItemIds]);

        using var generalStart = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var generalDoc = JsonDocument.Parse(await generalStart.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, generalStart.StatusCode);
        var generalSessionId = generalDoc.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(2, generalDoc.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());

        using var emptyLaunch = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { conceptId = emptyConceptId }));
        Assert.Equal(HttpStatusCode.NoContent, emptyLaunch.StatusCode);

        using var stillUnfinished = await owner.GetAsync($"/api/v1/review-sessions/{generalSessionId}");
        using var stillUnfinishedDoc = JsonDocument.Parse(await stillUnfinished.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, stillUnfinishedDoc.RootElement.GetProperty("completedAt").ValueKind);

        using var focusedStart = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { conceptId = conceptA.ConceptId }));
        using var focusedDoc = JsonDocument.Parse(await focusedStart.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, focusedStart.StatusCode);
        var focusedSessionId = focusedDoc.RootElement.GetProperty("id").GetGuid();
        Assert.NotEqual(generalSessionId, focusedSessionId);
        Assert.Equal(1, focusedDoc.RootElement.GetProperty("progress").GetProperty("totalItems").GetInt32());
        Assert.Equal(
            conceptA.ItemIds[0],
            focusedDoc.RootElement.GetProperty("currentItem").GetProperty("retrievalItemId").GetGuid());

        using var focusedResume = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { conceptId = conceptA.ConceptId }));
        using var focusedResumeDoc = JsonDocument.Parse(await focusedResume.Content.ReadAsStringAsync());
        Assert.Equal(focusedSessionId, focusedResumeDoc.RootElement.GetProperty("id").GetGuid());

        using var closedGeneral = await owner.GetAsync($"/api/v1/review-sessions/{generalSessionId}");
        using var closedGeneralDoc = JsonDocument.Parse(await closedGeneral.Content.ReadAsStringAsync());
        Assert.NotEqual(JsonValueKind.Null, closedGeneralDoc.RootElement.GetProperty("completedAt").ValueKind);

        using var endFocused = await owner.PostAsync($"/api/v1/review-sessions/{focusedSessionId}/end", null);
        Assert.Equal(HttpStatusCode.OK, endFocused.StatusCode);

        using var dueAfter = await owner.GetAsync("/api/v1/review-sessions/due");
        using var dueAfterDoc = JsonDocument.Parse(await dueAfter.Content.ReadAsStringAsync());
        Assert.Equal(2, dueAfterDoc.RootElement.GetProperty("totalDueCount").GetInt32());
    }

    [PostgresFact]
    public async Task ConfirmAndSubmitAnswerOnEarlyEndedSessionReturnConflictWithoutMutatingSchedule()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        var itemIds = await SeedItemsAsync(factory, "owner", count: 1);

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = started.RootElement.GetProperty("currentItem").GetProperty("sessionItemId").GetGuid();

        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A neural network learns patterns.");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        SchedulingState stateBeforeEnd;
        await using (var beforeScope = factory.Services.CreateAsyncScope())
        {
            var db = beforeScope.ServiceProvider.GetRequiredService<LearningDbContext>();
            stateBeforeEnd = (await db.RetrievalItemSchedulingStates
                .AsNoTracking()
                .SingleAsync(state => state.RetrievalItemId == itemIds[0]))
                .ToSchedulingState();
        }

        using var end = await owner.PostAsync($"/api/v1/review-sessions/{sessionId}/end", null);
        Assert.Equal(HttpStatusCode.OK, end.StatusCode);

        using var staleConfirm = await ConfirmAsync(owner, sessionId, sessionItemId, "Good");
        using var staleAnswer = await SubmitAsync(owner, sessionId, sessionItemId, "Another attempt.");
        Assert.Equal(HttpStatusCode.Conflict, staleConfirm.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, staleAnswer.StatusCode);

        await using var afterScope = factory.Services.CreateAsyncScope();
        var afterDb = afterScope.ServiceProvider.GetRequiredService<LearningDbContext>();
        Assert.Empty(await afterDb.ReviewLogs.AsNoTracking().ToArrayAsync());
        var stateAfterEnd = (await afterDb.RetrievalItemSchedulingStates
            .AsNoTracking()
            .SingleAsync(state => state.RetrievalItemId == itemIds[0]))
            .ToSchedulingState();
        Assert.Equal(stateBeforeEnd, stateAfterEnd);
    }

    [PostgresFact]
    public async Task IncludeEarlyNewDoesNotChurnUnfinishedSessionWhenDailyNewCapIsExhausted()
    {
        await using var factory = new ReviewApiFactory(useUnavailableEvaluator: false);
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        var dueTopic = await SeedConceptItemsAsync(factory, "owner", "Biology", "Genetics", "DNA", count: 1);
        await SetDueItemsAsync(factory, dueTopic.ItemIds);
        await SeedConceptItemsAsync(
            factory,
            "owner",
            "Physics",
            "Thermodynamics",
            "Entropy",
            count: 1,
            createdAt: DateTimeOffset.UtcNow);
        await UpdatePreferencesAsync(owner, targetDuration: 10, maximumDue: 20, maximumNew: 0, retention: 0.9);

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var sessionItemId = started.RootElement.GetProperty("currentItem").GetProperty("sessionItemId").GetGuid();

        using var answer = await SubmitAsync(owner, sessionId, sessionItemId, "A neural network learns patterns.");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var earlyLaunch = await owner.PostAsync(
            "/api/v1/review-sessions/daily",
            JsonContent(new { includeEarlyNew = true }));
        using var resumed = JsonDocument.Parse(await earlyLaunch.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, earlyLaunch.StatusCode);
        Assert.Equal(sessionId, resumed.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, resumed.RootElement.GetProperty("completedAt").ValueKind);
        Assert.Equal(
            "A neural network learns patterns.",
            resumed.RootElement.GetProperty("currentItem").GetProperty("answer").GetString());
    }

    [PostgresFact]
    public async Task SchedulePreviewsMatchConfirmedDueDatesAndHistorySurfacesResultingSchedule()
    {
        var utcNow = DateTimeOffset.UtcNow;
        var fixedNow = new DateTimeOffset(utcNow.Ticks - (utcNow.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
        await using var factory = new ReviewApiFactory(
            useUnavailableEvaluator: false,
            timeProvider: new FixedTimeProvider(fixedNow));
        using var owner = await factory.CreateDatabaseClientAsync();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken("owner"));

        var itemIds = await SeedItemsAsync(factory, "owner", count: 2);
        await SetDueItemsAsync(factory, itemIds);
        await UpdatePreferencesAsync(owner, targetDuration: 10, maximumDue: 20, maximumNew: 5, retention: 0.8);

        using var start = await owner.PostAsync("/api/v1/review-sessions/daily", null);
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        using var started = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
        Assert.Equal(2, started.RootElement.GetProperty("remainingDueCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, started.RootElement.GetProperty("lastConfirmedSchedule").ValueKind);

        var sessionId = started.RootElement.GetProperty("id").GetGuid();
        var firstItem = started.RootElement.GetProperty("currentItem");
        var firstSessionItemId = firstItem.GetProperty("sessionItemId").GetGuid();
        var schedule = firstItem.GetProperty("schedule");
        Assert.Equal("Review", schedule.GetProperty("state").GetString());
        Assert.True(schedule.GetProperty("retrievability").GetDouble() > 0);

        var previews = firstItem.GetProperty("ratingPreviews");
        foreach (var ratingName in new[] { "Again", "Hard", "Good", "Easy" })
        {
            var preview = previews.GetProperty(ratingName);
            Assert.True(preview.GetProperty("intervalDays").GetDouble() >= 1);
            Assert.True(preview.GetProperty("intervalHours").GetDouble() >= 24);
        }

        var predictedGoodDueAt = previews.GetProperty("Good").GetProperty("nextDueAt").GetDateTimeOffset();

        using var answer = await SubmitAsync(owner, sessionId, firstSessionItemId, "A neural network learns patterns.");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var confirm = await ConfirmAsync(owner, sessionId, firstSessionItemId, "Good");
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        using var confirmed = JsonDocument.Parse(await confirm.Content.ReadAsStringAsync());
        var lastConfirmed = confirmed.RootElement.GetProperty("lastConfirmedSchedule");
        Assert.Equal("Review", lastConfirmed.GetProperty("state").GetString());
        Assert.Equal("Good", lastConfirmed.GetProperty("rating").GetString());
        Assert.Equal(predictedGoodDueAt, lastConfirmed.GetProperty("nextDueAt").GetDateTimeOffset());
        Assert.Equal(1, confirmed.RootElement.GetProperty("remainingDueCount").GetInt32());

        using var end = await owner.PostAsync($"/api/v1/review-sessions/{sessionId}/end", null);
        Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        using var ended = JsonDocument.Parse(await end.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, ended.RootElement.GetProperty("currentItem").ValueKind);
        Assert.Equal(1, ended.RootElement.GetProperty("remainingDueCount").GetInt32());

        using var historyResponse = await owner.GetAsync("/api/v1/review-sessions/history");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
        var historyItem = Assert.Single(history.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Review", historyItem.GetProperty("resultingState").GetString());
        Assert.Equal(predictedGoodDueAt, historyItem.GetProperty("resultingDueAt").GetDateTimeOffset());
    }

    private static async Task<(Guid ConceptId, Guid[] ItemIds)> SeedConceptItemsAsync(
        ReviewApiFactory factory,
        string userId,
        string subject,
        string topic,
        string conceptName,
        int count,
        DateTimeOffset? createdAt = null,
        bool isActive = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var created = (createdAt ?? DateTimeOffset.UtcNow.AddDays(-2)).ToUniversalTime();
        var source = new LearningSource(userId, SourceText, subject: subject, topic: topic);
        var concept = new KnowledgeConcept(
            userId,
            source.Id,
            conceptName,
            $"{conceptName} definition.",
            null,
            SourceText,
            1,
            [],
            created);
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, created);
        var retrievalItems = Enumerable.Range(0, count)
            .Select(index =>
            {
                var item = new RetrievalItem(
                    userId,
                    source.Id,
                    $"{conceptName} Question {index}?",
                    RetrievalExerciseType.Recall,
                    "A reference answer.",
                    "Award credit for explaining how it learns patterns.",
                    new string('a', 64),
                    index,
                    [new RetrievalItemConcept(concept.Id, SourceText)],
                    created);
                if (!isActive)
                {
                    item.SetActive(false, created);
                }

                return item;
            })
            .ToArray();
        dbContext.Add(source);
        dbContext.Add(concept);
        dbContext.AddRange(retrievalItems);
        dbContext.AddRange(retrievalItems.Select(item => RetrievalItemSchedulingStateRecord.From(
            item.Id,
            new FsrsSchedulingEngine().Initialize(item.Id, created))));
        await dbContext.SaveChangesAsync();
        return (concept.Id, retrievalItems.Select(item => item.Id).ToArray());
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

    private static async Task SetDueItemsAsync(ReviewApiFactory factory, Guid[] retrievalItemIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var due = DateTimeOffset.UtcNow.AddDays(-1);
        var lastReview = due.AddDays(-9);
        var states = await dbContext.RetrievalItemSchedulingStates
            .Where(state => retrievalItemIds.Contains(state.RetrievalItemId))
            .ToArrayAsync();
        foreach (var state in states)
        {
            state.SetState(new SchedulingState(
                state.CardId,
                SchedulingCardState.Review,
                null,
                10,
                5,
                due,
                lastReview));
        }

        await dbContext.SaveChangesAsync();
    }

    private static async Task UpdatePreferencesAsync(
        HttpClient client,
        int targetDuration,
        int maximumDue,
        int maximumNew,
        double retention)
    {
        using var response = await client.PutAsync(
            "/api/v1/review-preferences",
            JsonContent(new
            {
                targetDurationMinutes = targetDuration,
                maximumDueItemsPerSession = maximumDue,
                maximumNewItemsPerUtcDay = maximumNew,
                desiredRetention = retention
            }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<Guid> SeedConnectedItemAsync(ReviewApiFactory factory, string userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LearningDbContext>();
        var createdAt = DateTimeOffset.UtcNow.AddDays(-2);
        var source = new LearningSource(userId, SourceText);
        var firstConcept = new KnowledgeConcept(
            userId,
            source.Id,
            "Neural network",
            "A network that learns patterns.",
            null,
            SourceText,
            1,
            [],
            createdAt);
        var secondConcept = new KnowledgeConcept(
            userId,
            source.Id,
            "Patterns",
            "Patterns are learned from examples.",
            null,
            SourceText,
            1,
            [],
            createdAt);
        firstConcept.SetReviewStatus(KnowledgeReviewStatus.Accepted, createdAt);
        secondConcept.SetReviewStatus(KnowledgeReviewStatus.Accepted, createdAt);
        var relationship = new KnowledgeRelationship(
            userId,
            source.Id,
            firstConcept.Id,
            secondConcept.Id,
            KnowledgeRelationshipType.Uses,
            SourceText,
            1,
            [],
            createdAt);
        relationship.SetReviewStatus(KnowledgeReviewStatus.Accepted, createdAt);
        var item = new RetrievalItem(
            userId,
            source.Id,
            "How are neural networks related to patterns?",
            RetrievalExerciseType.Connection,
            "A neural network uses learned patterns.",
            "Credit an accurate explanation of the approved relationship.",
            new string('b', 64),
            0,
            [
                new RetrievalItemConcept(firstConcept.Id, SourceText),
                new RetrievalItemConcept(secondConcept.Id, SourceText)
            ],
            createdAt,
            relationship.Id,
            SourceText);
        dbContext.AddRange(source, firstConcept, secondConcept, relationship, item);
        dbContext.Add(RetrievalItemSchedulingStateRecord.From(
            item.Id,
            new FsrsSchedulingEngine().Initialize(item.Id, createdAt)));
        await dbContext.SaveChangesAsync();
        return item.Id;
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

    private static Task<HttpResponseMessage> GrantProviderConsentAsync(HttpClient client) =>
        client.PostAsync(
            "/api/v1/provider-consent",
            JsonContent(new
            {
                accepted = true,
                disclosureVersion = ProviderConsentService.CurrentDisclosureVersion
            }));

    private sealed class ReviewApiFactory(
        bool useUnavailableEvaluator,
        string? followUpEvidence = null,
        double? desiredRetention = null,
        bool enforceProviderConsent = false,
        TimeProvider? timeProvider = null) :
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
        private readonly FakeAnswerEvaluator _fakeEvaluator = new(followUpEvidence);

        public int EvaluatorCallCount => _fakeEvaluator.CallCount;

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
            if (desiredRetention is not null)
            {
                builder.UseSetting("Scheduling:DesiredRetention", desiredRetention.Value.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
            }

            if (!useUnavailableEvaluator)
            {
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IAnswerEvaluator>();
                    services.AddSingleton<IAnswerEvaluator>(_fakeEvaluator);
                });
            }

            builder.ConfigureTestServices(services =>
            {
                if (!enforceProviderConsent)
                {
                    services.RemoveAll<IProviderConsentGate>();
                    services.AddSingleton<IProviderConsentGate, PermissiveProviderConsentGate>();
                }

                if (timeProvider is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(timeProvider);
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

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakeAnswerEvaluator(string? followUpEvidence) : IAnswerEvaluator
    {
        private int _callCount;

        public int CallCount => _callCount;

        public Task<AnswerEvaluationResult> EvaluateAsync(
            AnswerEvaluationInput input,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            return Task.FromResult(new AnswerEvaluationResult(
                AnswerEvaluationValidator.CurrentContractVersion,
                AnswerCorrectness.Correct,
                [],
                [],
                [SourceText],
                SourceText,
                SchedulingRating.Good,
                0.9,
                input.FollowUpAnswer is null ? followUpEvidence : null,
                input.FollowUpAnswer is null && followUpEvidence is not null,
                AnswerCompleteness.Complete,
                ConceptualUnderstanding.Demonstrated,
                AnswerRelevance.Relevant));
        }
    }
}
