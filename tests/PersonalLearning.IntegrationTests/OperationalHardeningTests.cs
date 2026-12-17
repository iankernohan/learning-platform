using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.IntegrationTests;

public sealed class OperationalHardeningTests
{
    private const string Issuer = "https://supabase.example.test/auth/v1";
    private const string Audience = "authenticated";
    private const string OperationalCategory = "PersonalLearning.Api.Operations";

    [Fact]
    public async Task HealthEndpointIsAnonymousAndDoesNotTouchDatabase()
    {
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:PersonalLearning"] = ""
            });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("ok", document.RootElement.GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task ReadinessEndpointReturnsReadyAnonymouslyAgainstReachablePostgres()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")!;
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:PersonalLearning"] = connectionString
            });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("ready", document.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ReadinessEndpointReturnsSanitizedUnavailableWhenDatabaseIsUnconfigured()
    {
        var loggerProvider = new InMemoryLoggerProvider();
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:PersonalLearning"] = ""
            },
            loggerProvider: loggerProvider);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Single(document.RootElement.EnumerateObject());
        Assert.Equal("unavailable", document.RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain("ConnectionStrings", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.OrdinalIgnoreCase);

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.Message.Contains("Endpoint=/health/ready", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=503", StringComparison.Ordinal) &&
                entry.Message.Contains("Reason=NotConfigured", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadinessEndpointReturnsSanitizedUnavailableWhenDatabaseIsUnreachable()
    {
        const string sentinelPassword = "super-secret-db-password-999";
        const string sentinelUser = "unreachable_probe_user";
        const string sentinelDatabase = "unreachable_learning_db";
        var loggerProvider = new InMemoryLoggerProvider();
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:PersonalLearning"] =
                    $"Host=127.0.0.1;Port=1;Database={sentinelDatabase};Username={sentinelUser};Password={sentinelPassword};Timeout=1",
                ["HealthChecks:ReadinessTimeoutSeconds"] = "2"
            },
            loggerProvider: loggerProvider);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var document = JsonDocument.Parse(body);
        Assert.Single(document.RootElement.EnumerateObject());
        Assert.Equal("unavailable", document.RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain(sentinelPassword, body, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelUser, body, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelDatabase, body, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", body, StringComparison.Ordinal);

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.Message.Contains("Endpoint=/health/ready", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=503", StringComparison.Ordinal));

        AssertNoSensitiveValuesInLogs(
            loggerProvider.Entries,
            sentinelPassword,
            sentinelUser,
            sentinelDatabase);
    }

    [Fact]
    public void ProductionStartupRejectsSigningKeyFailClosed()
    {
        var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = signingKey
            });

        var exception = Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
        Assert.Contains("Authentication:SigningKey", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(signingKey, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ForwardedHeaders:ForwardLimit", "0")]
    [InlineData("ForwardedHeaders:ForwardLimit", "11")]
    [InlineData("ForwardedHeaders:ForwardLimit", "not-a-number")]
    [InlineData("ForwardedHeaders:TrustAnyProxy", "not-a-bool")]
    [InlineData("ForwardedHeaders:KnownProxies", "10.0.0.5")]
    [InlineData("ForwardedHeaders:KnownProxies:0", "not-an-ip")]
    [InlineData("ForwardedHeaders:KnownNetworks", "10.0.0.0/8")]
    [InlineData("ForwardedHeaders:KnownNetworks:0", "not-a-cidr")]
    [InlineData("HealthChecks:ReadinessTimeoutSeconds", "0")]
    [InlineData("HealthChecks:ReadinessTimeoutSeconds", "31")]
    public void InvalidOperationalConfigurationFailsClosedAtStartup(string key, string value)
    {
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                [key] = value
            });

        Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
    }

    [Fact]
    public async Task ProductionUnhandledExceptionReturnsSanitizedProblemDetailsAndSanitizedLogs()
    {
        const string sentinelNote = "top-secret-learning-note-content-42";
        const string sentinelSecret = "Password=super-secret-db-pass-77";
        var loggerProvider = new InMemoryLoggerProvider();
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>(),
            loggerProvider: loggerProvider,
            configureTestServices: services =>
            {
                services.RemoveAll<ILearningSourceRepository>();
                services.AddScoped<ILearningSourceRepository>(_ =>
                    new ThrowingLearningSourceRepository(
                        $"Simulated database failure containing {sentinelSecret} and {sentinelNote}"));
            });
        using var client = factory.CreateClient();
        var jwt = factory.CreateAsymmetricToken("prod-user-1");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        using var payload = new StringContent(
            JsonSerializer.Serialize(new { originalText = sentinelNote }),
            Encoding.UTF8,
            "application/json");
        var response = await client.PostAsync("/api/v1/sources", payload);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(500, document.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("type").GetString()));
        Assert.False(document.RootElement.TryGetProperty("detail", out _));

        Assert.DoesNotContain(sentinelNote, body, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelSecret, body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ThrowingLearningSourceRepository", body, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
        Assert.DoesNotContain(jwt, body, StringComparison.Ordinal);

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Error &&
                entry.Message.Contains("ErrorCode=UnhandledException", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=500", StringComparison.Ordinal) &&
                entry.Message.Contains("Route=/api/v1/sources", StringComparison.Ordinal) &&
                entry.Message.Contains("ExceptionType=InvalidOperationException", StringComparison.Ordinal));

        AssertNoSensitiveValuesInLogs(
            loggerProvider.Entries,
            sentinelNote,
            sentinelSecret,
            jwt);
    }

    [Fact]
    public async Task ProductionClientAbortedRequestReturns499AndDoesNotLogError()
    {
        var loggerProvider = new InMemoryLoggerProvider();
        using var abortedCts = new CancellationTokenSource();
        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>(),
            loggerProvider: loggerProvider,
            configureTestServices: services =>
            {
                services.RemoveAll<ILearningSourceRepository>();
                services.AddScoped<ILearningSourceRepository>(_ =>
                    new CancelingLearningSourceRepository(abortedCts));
            });
        var jwt = factory.CreateAsymmetricToken("prod-user-cancel");
        var context = await factory.Server.SendAsync(httpContext =>
        {
            httpContext.RequestAborted = abortedCts.Token;
            httpContext.Request.Method = Microsoft.AspNetCore.Http.HttpMethods.Get;
            httpContext.Request.Path = "/api/v1/sources";
            httpContext.Request.Headers.Authorization = $"Bearer {jwt}";
        });

        Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status499ClientClosedRequest, context.Response.StatusCode);
        Assert.DoesNotContain(
            loggerProvider.Entries,
            entry => entry.LogLevel >= LogLevel.Error);
    }

    [Fact]
    public async Task ProductionForwardedHeadersAndHstsHonorTrustedProxyAndRejectUntrustedProxy()
    {
        using var defaultFactory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>(),
            enableRemoteIpOverride: true);
        using var defaultClient = defaultFactory.CreateClient();

        using (var untrustedRequest = CreateForwardedRequest("203.0.113.10"))
        {
            var response = await defaultClient.SendAsync(untrustedRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        }

        using (var loopbackRequest = CreateForwardedRequest("127.0.0.1"))
        {
            var response = await defaultClient.SendAsync(loopbackRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        }

        using var configuredProxyFactory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.5",
                ["ForwardedHeaders:KnownNetworks:0"] = "10.20.0.0/16"
            },
            enableRemoteIpOverride: true);
        using var configuredProxyClient = configuredProxyFactory.CreateClient();

        using (var knownProxyRequest = CreateForwardedRequest("10.0.0.5"))
        {
            var response = await configuredProxyClient.SendAsync(knownProxyRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        }

        using (var knownNetworkRequest = CreateForwardedRequest("10.20.1.9"))
        {
            var response = await configuredProxyClient.SendAsync(knownNetworkRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        }

        using (var unknownProxyRequest = CreateForwardedRequest("198.51.100.7"))
        {
            var response = await configuredProxyClient.SendAsync(unknownProxyRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        }

        using var trustAnyFactory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ForwardedHeaders:TrustAnyProxy"] = "true"
            },
            enableRemoteIpOverride: true);
        using var trustAnyClient = trustAnyFactory.CreateClient();

        using (var edgeProxyRequest = CreateForwardedRequest("198.51.100.7"))
        {
            var response = await trustAnyClient.SendAsync(edgeProxyRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        }

        using var developmentFactory = new OperationalApiFactory(
            environmentName: Environments.Development,
            settings: new Dictionary<string, string?>
            {
                ["ForwardedHeaders:TrustAnyProxy"] = "true"
            },
            enableRemoteIpOverride: true);
        using var developmentClient = developmentFactory.CreateClient();

        using (var developmentRequest = CreateForwardedRequest("127.0.0.1"))
        {
            var response = await developmentClient.SendAsync(developmentRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        }
    }

    [Fact]
    public async Task OperationalLogsRecordSanitizedStartupAndWorkflowOutcomesWithoutSecretsOrUserContent()
    {
        const string sentinelApiKey = "sk-synthetic-secret-api-key-98765";
        const string sentinelDbPassword = "synthetic-db-password-54321";
        const string sentinelNote = "private-original-learning-note-alpha-beta";
        const string sentinelAnswer = "private-user-review-answer-gamma-delta";
        var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        // 1. Verify Production startup summary logs AsymmetricJwks and disabled workflows by default.
        var prodLogs = new InMemoryLoggerProvider();
        using (var prodFactory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:PersonalLearning"] =
                    $"Host=localhost;Database=learning_test;Username=test;Password={sentinelDbPassword}"
            },
            loggerProvider: prodLogs))
        {
            _ = prodFactory.Services;

            Assert.Contains(
                prodLogs.Entries,
                entry => entry.Category == OperationalCategory &&
                    entry.Message.Contains("Environment=Production", StringComparison.Ordinal) &&
                    entry.Message.Contains("AuthMode=AsymmetricJwks", StringComparison.Ordinal) &&
                    entry.Message.Contains("DatabaseConfigured=True", StringComparison.Ordinal));
            Assert.Contains(
                prodLogs.Entries,
                entry => entry.Category == OperationalCategory &&
                    entry.Message.Contains("Workflow=KnowledgeProcessing", StringComparison.Ordinal) &&
                    entry.Message.Contains("Enabled=False", StringComparison.Ordinal) &&
                    entry.Message.Contains("Provider=Unavailable", StringComparison.Ordinal));
            Assert.Contains(
                prodLogs.Entries,
                entry => entry.Category == OperationalCategory &&
                    entry.Message.Contains("Workflow=RetrievalItemGeneration", StringComparison.Ordinal) &&
                    entry.Message.Contains("Enabled=False", StringComparison.Ordinal) &&
                    entry.Message.Contains("Provider=Unavailable", StringComparison.Ordinal));
            Assert.Contains(
                prodLogs.Entries,
                entry => entry.Category == OperationalCategory &&
                    entry.Message.Contains("Workflow=ReviewEvaluation", StringComparison.Ordinal) &&
                    entry.Message.Contains("Enabled=False", StringComparison.Ordinal) &&
                    entry.Message.Contains("Provider=Unavailable", StringComparison.Ordinal));

            AssertNoSensitiveValuesInLogs(prodLogs.Entries, sentinelDbPassword);
        }

        // 2. Verify enabled workflow startup summary omits ApiKey, SigningKey, and DB password.
        var enabledLogs = new InMemoryLoggerProvider();
        using (var enabledFactory = new OperationalApiFactory(
            environmentName: Environments.Development,
            settings: new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = signingKey,
                ["ConnectionStrings:PersonalLearning"] =
                    $"Host=localhost;Database=learning_test;Username=test;Password={sentinelDbPassword}",
                ["KnowledgeProcessing:OpenAI:Enabled"] = "true",
                ["KnowledgeProcessing:OpenAI:ApiKey"] = sentinelApiKey,
                ["KnowledgeProcessing:OpenAI:Model"] = "gpt-6-luna",
                ["KnowledgeProcessing:OpenAI:DataTransmissionApproved"] = "true",
                ["KnowledgeProcessing:OpenAI:ProviderControlsVerified"] = "true",
                ["KnowledgeProcessing:OpenAI:MaxInputBytes"] = "32768",
                ["KnowledgeProcessing:OpenAI:MaxOutputTokens"] = "2048",
                ["KnowledgeProcessing:OpenAI:MaxRequestBytes"] = "131072",
                ["KnowledgeProcessing:OpenAI:MaxResponseBytes"] = "131072",
                ["KnowledgeProcessing:OpenAI:MaxRequestsPerProcess"] = "10",
                ["KnowledgeProcessing:OpenAI:MaxRetries"] = "1",
                ["KnowledgeProcessing:OpenAI:RequestTimeoutSeconds"] = "5"
            },
            loggerProvider: enabledLogs))
        {
            _ = enabledFactory.Services;

            Assert.Contains(
                enabledLogs.Entries,
                entry => entry.Category == OperationalCategory &&
                    entry.Message.Contains("Environment=Development", StringComparison.Ordinal) &&
                    entry.Message.Contains("AuthMode=LocalSigningKey", StringComparison.Ordinal));
            Assert.Contains(
                enabledLogs.Entries,
                entry => entry.Category == OperationalCategory &&
                    entry.Message.Contains("Workflow=KnowledgeProcessing", StringComparison.Ordinal) &&
                    entry.Message.Contains("Enabled=True", StringComparison.Ordinal) &&
                    entry.Message.Contains("Provider=OpenAI", StringComparison.Ordinal) &&
                    entry.Message.Contains("Model=gpt-6-luna", StringComparison.Ordinal));

            AssertNoSensitiveValuesInLogs(enabledLogs.Entries, sentinelApiKey, signingKey, sentinelDbPassword);
        }

        // 3. Verify workflow failure logs record sanitized metadata and exclude notes, answers, and JWTs.
        var workflowLogs = new InMemoryLoggerProvider();
        var sessionId = Guid.NewGuid();
        var sessionItemId = Guid.NewGuid();
        var source = new LearningSource("workflow-user-1", sentinelNote);
        var sourceId = source.Id;
        var acceptedConcept = new KnowledgeConcept(
            "workflow-user-1",
            sourceId,
            "Spaced Repetition",
            sentinelNote,
            null,
            sentinelNote,
            0.95,
            [],
            DateTimeOffset.UtcNow);
        acceptedConcept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);

        using var workflowFactory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:PersonalLearning"] =
                    $"Host=localhost;Database=learning_test;Username=test;Password={sentinelDbPassword}"
            },
            loggerProvider: workflowLogs,
            configureTestServices: services =>
            {
                services.RemoveAll<IProviderConsentGate>();
                services.AddScoped<IProviderConsentGate, PermissiveProviderConsentGate>();
                services.RemoveAll<ILearningSourceRepository>();
                services.AddScoped<ILearningSourceRepository>(_ => new StubLearningSourceRepository(source));
                services.RemoveAll<IKnowledgeRepository>();
                services.AddScoped<IKnowledgeRepository>(_ => new StubKnowledgeRepository(
                    new KnowledgeGraph([acceptedConcept], [], [])));
                services.RemoveAll<IRetrievalItemRepository>();
                services.AddScoped<IRetrievalItemRepository>(_ => new StubRetrievalItemRepository());
                services.RemoveAll<IReviewSessionRepository>();
                services.AddScoped<IReviewSessionRepository>(_ => new StubReviewSessionRepository(
                    new ReviewAnswerContext(
                        sessionId,
                        sessionItemId,
                        Guid.NewGuid(),
                        1,
                        "Explain the core concept.",
                        "Reference answer.",
                        "Rubric.",
                        [sentinelNote],
                        null,
                        null,
                        null,
                        null,
                        null)));
            });
        using var workflowClient = workflowFactory.CreateClient();
        var jwt = workflowFactory.CreateAsymmetricToken("workflow-user-1");
        workflowClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        var processResponse = await workflowClient.PostAsync($"/api/v1/sources/{sourceId}/process", content: null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, processResponse.StatusCode);

        var generateResponse = await workflowClient.PostAsync(
            $"/api/v1/sources/{sourceId}/retrieval-items",
            content: null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, generateResponse.StatusCode);

        using var answerPayload = new StringContent(
            JsonSerializer.Serialize(new
            {
                sessionItemId,
                answer = sentinelAnswer,
                isFollowUp = false
            }),
            Encoding.UTF8,
            "application/json");
        var evaluateResponse = await workflowClient.PostAsync(
            $"/api/v1/review-sessions/{sessionId}/answers",
            answerPayload);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, evaluateResponse.StatusCode);

        Assert.Contains(
            workflowLogs.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.Message.Contains("Workflow=KnowledgeProcessing", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ProviderUnavailable", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=503", StringComparison.Ordinal));
        Assert.Contains(
            workflowLogs.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.Message.Contains("Workflow=RetrievalItemGeneration", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ProviderUnavailable", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=503", StringComparison.Ordinal));
        Assert.Contains(
            workflowLogs.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.Message.Contains("Workflow=ReviewEvaluation", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ProviderUnavailable", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=503", StringComparison.Ordinal));

        AssertNoSensitiveValuesInLogs(
            workflowLogs.Entries,
            sentinelDbPassword,
            sentinelNote,
            sentinelAnswer,
            jwt);
    }

    [Fact]
    public async Task KnowledgeProcessingValidationFailureLogsStructuredReasonWithoutUserContent()
    {
        const string sentinelNote = "private-note-for-validation-logging-check";
        const string sentinelName = "private-concept-name-771";
        const string sentinelDefinition = "private-concept-definition-882";
        const string sentinelEvidence = "fabricated-evidence-993-not-in-source";
        var loggerProvider = new InMemoryLoggerProvider();
        var source = new LearningSource("validation-log-user", sentinelNote);

        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>(),
            loggerProvider: loggerProvider,
            configureTestServices: services =>
            {
                services.RemoveAll<IProviderConsentGate>();
                services.AddScoped<IProviderConsentGate, PermissiveProviderConsentGate>();
                services.RemoveAll<ILearningSourceRepository>();
                services.AddScoped<ILearningSourceRepository>(_ => new StubLearningSourceRepository(source));
                services.RemoveAll<IKnowledgeRepository>();
                services.AddScoped<IKnowledgeRepository>(_ => new StubKnowledgeRepository(new KnowledgeGraph([], [], [])));
                services.RemoveAll<IKnowledgeProcessor>();
                services.AddSingleton<IKnowledgeProcessor>(new InvalidExtractionStubProcessor(
                    sentinelName,
                    sentinelDefinition,
                    sentinelEvidence));
            });

        using var client = factory.CreateClient();
        var jwt = factory.CreateAsymmetricToken("validation-log-user");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        using var processResponse = await client.PostAsync($"/api/v1/sources/{source.Id}/process", content: null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, processResponse.StatusCode);

        using var capturePayload = new StringContent(
            JsonSerializer.Serialize(new { originalText = sentinelNote }),
            Encoding.UTF8,
            "application/json");
        using var captureResponse = await client.PostAsync("/api/v1/sources/capture-and-process", capturePayload);
        Assert.Equal(HttpStatusCode.OK, captureResponse.StatusCode);

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Warning &&
                entry.Message.Contains("Workflow=KnowledgeProcessing", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ValidationFailed", StringComparison.Ordinal) &&
                entry.Message.Contains("Reason=ConceptEvidenceNotFound", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=422", StringComparison.Ordinal));
        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Warning &&
                entry.Message.Contains("Workflow=KnowledgeProcessing", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ValidationFailed", StringComparison.Ordinal) &&
                entry.Message.Contains("Reason=ConceptEvidenceNotFound", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=200", StringComparison.Ordinal));

        AssertNoSensitiveValuesInLogs(
            loggerProvider.Entries,
            sentinelNote,
            sentinelName,
            sentinelDefinition,
            sentinelEvidence,
            jwt);
    }

    [Fact]
    public async Task RetrievalGenerationProviderFailureLogsSafeDiagnosticsForGenerateAndCaptureAndProcess()
    {
        const string sentinelNote = "private-retrieval-note-content-196";
        const string sentinelConceptName = "private-retrieval-concept-196";
        const string sentinelDefinition = "private-retrieval-definition-196";
        var loggerProvider = new InMemoryLoggerProvider();
        var source = new LearningSource("retrieval-diag-user", sentinelNote);
        var acceptedConcept = new KnowledgeConcept(
            "retrieval-diag-user",
            source.Id,
            sentinelConceptName,
            sentinelDefinition,
            null,
            sentinelNote,
            0.95,
            [],
            DateTimeOffset.UtcNow);
        acceptedConcept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);

        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>(),
            loggerProvider: loggerProvider,
            configureTestServices: services =>
            {
                services.RemoveAll<IProviderConsentGate>();
                services.AddScoped<IProviderConsentGate, PermissiveProviderConsentGate>();
                services.RemoveAll<ILearningSourceRepository>();
                services.AddSingleton<ILearningSourceRepository>(new StatefulStubLearningSourceRepository(source));
                services.RemoveAll<IKnowledgeRepository>();
                services.AddSingleton<IKnowledgeRepository>(new StatefulStubKnowledgeRepository(
                    source.Id,
                    new KnowledgeGraph([acceptedConcept], [], [])));
                services.RemoveAll<IRetrievalItemRepository>();
                services.AddScoped<IRetrievalItemRepository>(_ => new StubRetrievalItemRepository());
                services.RemoveAll<IKnowledgeProcessor>();
                services.AddSingleton<IKnowledgeProcessor>(new ValidExtractionStubProcessor(
                    sentinelConceptName,
                    sentinelDefinition,
                    sentinelNote));
                services.RemoveAll<IRetrievalItemGenerator>();
                services.AddSingleton<IRetrievalItemGenerator>(new FailingRetrievalGeneratorStub(
                    new RetrievalItemProviderException(
                        "provider_request_failed",
                        providerStatusCode: 400,
                        providerErrorType: "invalid_request_error",
                        providerErrorCode: "invalid_json_schema",
                        providerErrorParam: "text.format.schema")));
            });

        using var client = factory.CreateClient();
        var jwt = factory.CreateAsymmetricToken("retrieval-diag-user");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        using var generateResponse = await client.PostAsync(
            $"/api/v1/sources/{source.Id}/retrieval-items",
            content: null);
        var generateBody = await generateResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadGateway, generateResponse.StatusCode);
        Assert.Equal("application/problem+json", generateResponse.Content.Headers.ContentType?.MediaType);
        using (var problem = JsonDocument.Parse(generateBody))
        {
            Assert.Equal(502, problem.RootElement.GetProperty("status").GetInt32());
            Assert.Equal(
                "Retrieval generation could not be completed. Please try again.",
                problem.RootElement.GetProperty("detail").GetString());
        }

        Assert.DoesNotContain("invalid_json_schema", generateBody, StringComparison.Ordinal);
        Assert.DoesNotContain("text.format.schema", generateBody, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelNote, generateBody, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelConceptName, generateBody, StringComparison.Ordinal);

        using var capturePayload = new StringContent(
            JsonSerializer.Serialize(new { originalText = sentinelNote }),
            Encoding.UTF8,
            "application/json");
        using var captureResponse = await client.PostAsync("/api/v1/sources/capture-and-process", capturePayload);
        var captureBody = await captureResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, captureResponse.StatusCode);
        using (var captureDoc = JsonDocument.Parse(captureBody))
        {
            Assert.True(captureDoc.RootElement.GetProperty("saved").GetBoolean());
            Assert.True(captureDoc.RootElement.GetProperty("extracted").GetBoolean());
            Assert.Equal(0, captureDoc.RootElement.GetProperty("itemsGenerated").GetInt32());
        }

        Assert.DoesNotContain("invalid_json_schema", captureBody, StringComparison.Ordinal);
        Assert.DoesNotContain("text.format.schema", captureBody, StringComparison.Ordinal);

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Error &&
                entry.Message.Contains("Workflow=RetrievalItemGeneration", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ProviderFailed", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderCode=provider_request_failed", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderStatusCode=400", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderErrorType=invalid_request_error", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderErrorCode=invalid_json_schema", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderErrorParam=text.format.schema", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=502", StringComparison.Ordinal));

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Warning &&
                entry.Message.Contains("Workflow=RetrievalItemGeneration", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ProviderFailed", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderCode=provider_request_failed", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderStatusCode=400", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderErrorType=invalid_request_error", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderErrorCode=invalid_json_schema", StringComparison.Ordinal) &&
                entry.Message.Contains("ProviderErrorParam=text.format.schema", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=200", StringComparison.Ordinal));

        AssertNoSensitiveValuesInLogs(
            loggerProvider.Entries,
            sentinelNote,
            sentinelConceptName,
            sentinelDefinition,
            jwt);
    }

    [Fact]
    public async Task RetrievalGenerationValidationFailureLogsStructuredReasonWithoutUserContent()
    {
        const string sentinelNote = "private-retrieval-validation-note-201";
        const string sentinelConceptName = "private-retrieval-validation-concept-201";
        const string sentinelDefinition = "private-retrieval-validation-definition-201";
        const string sentinelPrompt = "private-model-prompt-201";
        const string sentinelAnswer = "private-model-answer-201";
        const string sentinelEvidence = "fabricated-retrieval-evidence-201";
        var loggerProvider = new InMemoryLoggerProvider();
        var source = new LearningSource("retrieval-val-user", sentinelNote);
        var acceptedConcept = new KnowledgeConcept(
            "retrieval-val-user",
            source.Id,
            sentinelConceptName,
            sentinelDefinition,
            null,
            sentinelNote,
            0.95,
            [],
            DateTimeOffset.UtcNow);
        acceptedConcept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);

        using var factory = new OperationalApiFactory(
            environmentName: Environments.Production,
            settings: new Dictionary<string, string?>(),
            loggerProvider: loggerProvider,
            configureTestServices: services =>
            {
                services.RemoveAll<IProviderConsentGate>();
                services.AddScoped<IProviderConsentGate, PermissiveProviderConsentGate>();
                services.RemoveAll<ILearningSourceRepository>();
                services.AddSingleton<ILearningSourceRepository>(new StatefulStubLearningSourceRepository(source));
                services.RemoveAll<IKnowledgeRepository>();
                services.AddSingleton<IKnowledgeRepository>(new StatefulStubKnowledgeRepository(
                    source.Id,
                    new KnowledgeGraph([acceptedConcept], [], [])));
                services.RemoveAll<IRetrievalItemRepository>();
                services.AddScoped<IRetrievalItemRepository>(_ => new StubRetrievalItemRepository());
                services.RemoveAll<IKnowledgeProcessor>();
                services.AddSingleton<IKnowledgeProcessor>(new ValidExtractionStubProcessor(
                    sentinelConceptName,
                    sentinelDefinition,
                    sentinelNote));
                services.RemoveAll<IRetrievalItemGenerator>();
                services.AddSingleton<IRetrievalItemGenerator>(new InvalidRetrievalContractStub(
                    sentinelPrompt,
                    sentinelAnswer,
                    sentinelEvidence));
            });

        using var client = factory.CreateClient();
        var jwt = factory.CreateAsymmetricToken("retrieval-val-user");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

        using var generateResponse = await client.PostAsync(
            $"/api/v1/sources/{source.Id}/retrieval-items",
            content: null);
        var generateBody = await generateResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, generateResponse.StatusCode);
        Assert.DoesNotContain(sentinelNote, generateBody, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelPrompt, generateBody, StringComparison.Ordinal);
        Assert.DoesNotContain(sentinelEvidence, generateBody, StringComparison.Ordinal);

        using var capturePayload = new StringContent(
            JsonSerializer.Serialize(new { originalText = sentinelNote }),
            Encoding.UTF8,
            "application/json");
        using var captureResponse = await client.PostAsync("/api/v1/sources/capture-and-process", capturePayload);
        var captureBody = await captureResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, captureResponse.StatusCode);
        using (var captureDoc = JsonDocument.Parse(captureBody))
        {
            Assert.True(captureDoc.RootElement.GetProperty("saved").GetBoolean());
            Assert.True(captureDoc.RootElement.GetProperty("extracted").GetBoolean());
            Assert.Equal(0, captureDoc.RootElement.GetProperty("itemsGenerated").GetInt32());
        }

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Warning &&
                entry.EventId.Id == 1008 &&
                entry.Message.Contains("Workflow=RetrievalItemGeneration", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ValidationFailed", StringComparison.Ordinal) &&
                entry.Message.Contains("Reason=ItemEvidenceNotFound", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=422", StringComparison.Ordinal));

        Assert.Contains(
            loggerProvider.Entries,
            entry => entry.Category == OperationalCategory &&
                entry.LogLevel == LogLevel.Warning &&
                entry.EventId.Id == 1008 &&
                entry.Message.Contains("Workflow=RetrievalItemGeneration", StringComparison.Ordinal) &&
                entry.Message.Contains("ErrorCode=ValidationFailed", StringComparison.Ordinal) &&
                entry.Message.Contains("Reason=ItemEvidenceNotFound", StringComparison.Ordinal) &&
                entry.Message.Contains("StatusCode=200", StringComparison.Ordinal));

        AssertNoSensitiveValuesInLogs(
            loggerProvider.Entries,
            sentinelNote,
            sentinelConceptName,
            sentinelDefinition,
            sentinelPrompt,
            sentinelAnswer,
            sentinelEvidence,
            jwt);
    }

    private static HttpRequestMessage CreateForwardedRequest(string remoteIp)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Host = "api.example.test";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "198.51.100.42");
        request.Headers.Add(RemoteIpStartupFilter.HeaderName, remoteIp);
        return request;
    }

    private static void AssertNoSensitiveValuesInLogs(
        IReadOnlyCollection<CapturedLogEntry> entries,
        params string[] sensitiveValues)
    {
        foreach (var entry in entries)
        {
            foreach (var secret in sensitiveValues)
            {
                Assert.DoesNotContain(secret, entry.Message, StringComparison.Ordinal);
                if (entry.ExceptionText is not null)
                {
                    Assert.DoesNotContain(secret, entry.ExceptionText, StringComparison.Ordinal);
                }
            }
        }
    }

    private sealed class OperationalApiFactory(
        string environmentName,
        IReadOnlyDictionary<string, string?> settings,
        InMemoryLoggerProvider? loggerProvider = null,
        Action<IServiceCollection>? configureTestServices = null,
        bool enableRemoteIpOverride = false) : WebApplicationFactory<Program>
    {
        private const string KeyId = "operational-hardening-test-key";
        private readonly RSA _rsa = RSA.Create(2048);

        public string CreateAsymmetricToken(string subject)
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

            foreach (var pair in settings)
            {
                builder.UseSetting(pair.Key, pair.Value);
            }

            if (loggerProvider is not null)
            {
                builder.ConfigureLogging(logging => logging.AddProvider(loggerProvider));
            }

            builder.ConfigureTestServices(services =>
            {
                services.Configure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options => options.Backchannel = new HttpClient(
                        new DiscoveryResponseHandler(_rsa.ExportParameters(false))));

                if (enableRemoteIpOverride)
                {
                    services.AddTransient<IStartupFilter, RemoteIpStartupFilter>();
                }

                configureTestServices?.Invoke(services);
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

    private sealed class RemoteIpStartupFilter : IStartupFilter
    {
        public const string HeaderName = "X-Test-Remote-Ip";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    if (context.Request.Headers.TryGetValue(HeaderName, out var values) &&
                        IPAddress.TryParse(values.ToString(), out var ipAddress))
                    {
                        context.Connection.RemoteIpAddress = ipAddress;
                    }

                    await nextMiddleware();
                });

                next(app);
            };
        }
    }

    private sealed record CapturedLogEntry(
        string Category,
        LogLevel LogLevel,
        EventId EventId,
        string Message,
        string? ExceptionText);

    private sealed class InMemoryLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<CapturedLogEntry> _entries = new();

        public IReadOnlyCollection<CapturedLogEntry> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName) => new InMemoryLogger(categoryName, _entries);

        public void Dispose()
        {
        }

        private sealed class InMemoryLogger(
            string categoryName,
            ConcurrentQueue<CapturedLogEntry> entries) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                entries.Enqueue(new CapturedLogEntry(
                    categoryName,
                    logLevel,
                    eventId,
                    formatter(state, exception),
                    exception?.ToString()));
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class ThrowingLearningSourceRepository(string message) : ILearningSourceRepository
    {
        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);

        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);

        public Task<LearningSource?> TryStartProcessingAsync(Guid sourceId, string userId, Guid attemptId, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);

        public Task FailProcessingAsync(Guid sourceId, string userId, Guid attemptId, string errorCode, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);

        public Task<LearningSourcePage> ListByUserAsync(string userId, int offset, int limit, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);

        public Task<bool> DeleteByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);
    }

    private sealed class StubLearningSourceRepository(LearningSource source) : ILearningSourceRepository
    {
        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<LearningSource?>(source);

        public Task<LearningSource?> TryStartProcessingAsync(Guid sourceId, string userId, Guid attemptId, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken) =>
            Task.FromResult<LearningSource?>(source);

        public Task FailProcessingAsync(Guid sourceId, string userId, Guid attemptId, string errorCode, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<LearningSourcePage> ListByUserAsync(string userId, int offset, int limit, CancellationToken cancellationToken) =>
            Task.FromResult(new LearningSourcePage([source], offset, limit, 1));

        public Task<bool> DeleteByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class StubReviewSessionRepository(ReviewAnswerContext context) : IReviewSessionRepository
    {
        public Task<ReviewSelectionContext> GetSelectionContextAsync(string userId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(new ReviewSelectionContext([], new HashSet<Guid>()));

        public Task<ReviewSession?> StartOrResumeAsync(string userId, DateTimeOffset now, Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems, CancellationToken cancellationToken, ReviewSessionLaunchScope? scope = null) =>
            Task.FromResult<ReviewSession?>(null);

        public Task<ReviewSession?> EndAsync(Guid sessionId, string userId, DateTimeOffset endedAt, CancellationToken cancellationToken) =>
            Task.FromResult<ReviewSession?>(null);

        public Task<ReviewSession?> GetByIdAndUserAsync(Guid sessionId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<ReviewSession?>(null);

        public Task<ReviewAnswerContext?> GetCurrentAnswerContextAsync(Guid sessionId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<ReviewAnswerContext?>(context);

        public Task<bool> SaveEvaluationAsync(Guid sessionId, string userId, Guid sessionItemId, string answer, string? followUpAnswer, string evaluationJson, CancellationToken cancellationToken, string? followUpTurnsJson = null, string? expectedPriorFollowUpTurnsJson = null, string? expectedPriorFollowUpAnswer = null) =>
            Task.FromResult(false);

        public Task<ReviewConfirmationResult> ConfirmCurrentItemAsync(Guid sessionId, string userId, Guid sessionItemId, SchedulingRating rating, DateTimeOffset reviewedAt, Func<SchedulingState, SchedulingState> review, CancellationToken cancellationToken) =>
            Task.FromResult(ReviewConfirmationResult.NotFound);

        public Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(string userId, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReviewLog>>([]);
    }

    private sealed class CancelingLearningSourceRepository(CancellationTokenSource abortedCts)
        : ILearningSourceRepository
    {
        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken) =>
            CancelAndThrow(cancellationToken);

        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            CancelAndThrow<LearningSource?>(cancellationToken);

        public Task<LearningSource?> TryStartProcessingAsync(Guid sourceId, string userId, Guid attemptId, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken) =>
            CancelAndThrow<LearningSource?>(cancellationToken);

        public Task FailProcessingAsync(Guid sourceId, string userId, Guid attemptId, string errorCode, DateTimeOffset now, CancellationToken cancellationToken) =>
            CancelAndThrow(cancellationToken);

        public Task<LearningSourcePage> ListByUserAsync(string userId, int offset, int limit, CancellationToken cancellationToken) =>
            CancelAndThrow<LearningSourcePage>(cancellationToken);

        public Task<bool> DeleteByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            CancelAndThrow<bool>(cancellationToken);

        private Task CancelAndThrow(CancellationToken cancellationToken)
        {
            abortedCts.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            throw new OperationCanceledException(cancellationToken);
        }

        private Task<T> CancelAndThrow<T>(CancellationToken cancellationToken)
        {
            abortedCts.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private sealed class StubKnowledgeRepository(KnowledgeGraph graph) : IKnowledgeRepository
    {
        public Task<KnowledgeGraph> GetBySourceAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(graph);

        public Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(Guid conceptId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<KnowledgeConcept?>(null);

        public Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(Guid relationshipId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<KnowledgeRelationship?>(null);

        public Task SaveExtractionAsync(Guid sourceId, string userId, Guid attemptId, IReadOnlyList<KnowledgeConcept> concepts, IReadOnlyList<KnowledgeRelationship> relationships, IReadOnlyList<KnowledgeReviewEvent> reviewHistory, string? subject, string? topic, string[]? tags, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SaveConceptReviewAsync(KnowledgeConcept concept, KnowledgeReviewEvent reviewEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SaveRelationshipReviewAsync(KnowledgeRelationship relationship, KnowledgeReviewEvent reviewEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class StubRetrievalItemRepository : IRetrievalItemRepository
    {
        public Task<RetrievalItemMutationResult> UpdateIfNotInUnfinishedSessionAsync(Guid itemId, string userId, string prompt, RetrievalExerciseType exerciseType, string referenceAnswer, string evaluationRubric, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(RetrievalItemMutationResult.NotFound);

        public Task<RetrievalItemMutationResult> SetActiveIfNotInUnfinishedSessionAsync(Guid itemId, string userId, bool isActive, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(RetrievalItemMutationResult.NotFound);

        public Task<IReadOnlyList<RetrievalItem>> GetBySourceAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RetrievalItem>>([]);

        public Task<RetrievalItem?> FindByIdAndUserAsync(Guid itemId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<RetrievalItem?>(null);

        public Task<IReadOnlyList<RetrievalItem>?> FindGenerationAsync(Guid sourceId, string userId, string knowledgeFingerprint, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RetrievalItem>?>(null);

        public Task<IReadOnlyList<RetrievalItem>?> SaveGenerationAsync(Guid sourceId, string userId, string knowledgeFingerprint, IReadOnlyList<RetrievalItem> items, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RetrievalItem>?>(items);
    }

    private sealed class InvalidExtractionStubProcessor(
        string conceptName,
        string conceptDefinition,
        string fabricatedEvidence) : IKnowledgeProcessor
    {
        public Task<KnowledgeExtractionContract> ExtractAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    new ExtractedConcept(
                        "c1",
                        conceptName,
                        conceptDefinition,
                        null,
                        fabricatedEvidence,
                        0.95,
                        [])
                ],
                []));
    }

    private sealed class ValidExtractionStubProcessor(
        string conceptName,
        string conceptDefinition,
        string validEvidence) : IKnowledgeProcessor
    {
        public Task<KnowledgeExtractionContract> ExtractAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    new ExtractedConcept(
                        "c1",
                        conceptName,
                        conceptDefinition,
                        null,
                        validEvidence,
                        0.95,
                        [])
                ],
                []));
    }

    private sealed class FailingRetrievalGeneratorStub(
        RetrievalItemProviderException exception) : IRetrievalItemGenerator
    {
        public Task<RetrievalItemGenerationContract> GenerateAsync(
            RetrievalItemGenerationRequest request,
            CancellationToken cancellationToken) =>
            throw exception;
    }

    private sealed class InvalidRetrievalContractStub(
        string prompt,
        string referenceAnswer,
        string fabricatedEvidence) : IRetrievalItemGenerator
    {
        public Task<RetrievalItemGenerationContract> GenerateAsync(
            RetrievalItemGenerationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem(
                        "Recall",
                        [request.Concepts[0].Id],
                        null,
                        prompt,
                        referenceAnswer,
                        "Award credit for accurate recall.",
                        [fabricatedEvidence])
                ]));
    }

    private sealed class StatefulStubKnowledgeRepository : IKnowledgeRepository
    {
        private readonly ConcurrentDictionary<Guid, KnowledgeGraph> _graphs = new();

        public StatefulStubKnowledgeRepository(Guid initialSourceId, KnowledgeGraph initialGraph)
        {
            _graphs[initialSourceId] = initialGraph;
        }

        public Task<KnowledgeGraph> GetBySourceAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(_graphs.TryGetValue(sourceId, out var graph)
                ? graph
                : new KnowledgeGraph([], [], []));

        public Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(Guid conceptId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<KnowledgeConcept?>(null);

        public Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(Guid relationshipId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult<KnowledgeRelationship?>(null);

        public Task SaveExtractionAsync(
            Guid sourceId,
            string userId,
            Guid attemptId,
            IReadOnlyList<KnowledgeConcept> concepts,
            IReadOnlyList<KnowledgeRelationship> relationships,
            IReadOnlyList<KnowledgeReviewEvent> reviewHistory,
            string? subject,
            string? topic,
            string[]? tags,
            CancellationToken cancellationToken)
        {
            _graphs[sourceId] = new KnowledgeGraph(concepts, relationships, reviewHistory);
            return Task.CompletedTask;
        }

        public Task SaveConceptReviewAsync(KnowledgeConcept concept, KnowledgeReviewEvent reviewEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SaveRelationshipReviewAsync(KnowledgeRelationship relationship, KnowledgeReviewEvent reviewEvent, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class StatefulStubLearningSourceRepository : ILearningSourceRepository
    {
        private readonly ConcurrentDictionary<Guid, LearningSource> _sources = new();

        public StatefulStubLearningSourceRepository(LearningSource initialSource)
        {
            _sources[initialSource.Id] = initialSource;
        }

        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken)
        {
            _sources[learningSource.Id] = learningSource;
            return Task.CompletedTask;
        }

        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(_sources.TryGetValue(sourceId, out var found) && found.UserId == userId ? found : null);

        public Task<LearningSource?> TryStartProcessingAsync(Guid sourceId, string userId, Guid attemptId, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken) =>
            FindByIdAndUserAsync(sourceId, userId, cancellationToken);

        public Task FailProcessingAsync(Guid sourceId, string userId, Guid attemptId, string errorCode, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<LearningSourcePage> ListByUserAsync(string userId, int offset, int limit, CancellationToken cancellationToken)
        {
            var items = _sources.Values.Where(s => s.UserId == userId).ToArray();
            return Task.FromResult(new LearningSourcePage(items, offset, limit, items.Length));
        }

        public Task<bool> DeleteByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(_sources.TryRemove(sourceId, out _));
    }
}
