using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using PersonalLearning.Api.Identity;
using PersonalLearning.Api.AiConsent;
using PersonalLearning.Api.Knowledge;
using PersonalLearning.Api.LearningSources;
using PersonalLearning.Api.RetrievalItems;
using PersonalLearning.Api.Dashboard;
using PersonalLearning.Api.ReviewPreferences;
using PersonalLearning.Api.ReviewSessions;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Dashboard;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.Persistence;
using PersonalLearning.Infrastructure.ReviewSessions;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.Scheduling;

var builder = WebApplication.CreateBuilder(args);

var issuer = builder.Configuration["Authentication:Issuer"];
var audience = builder.Configuration["Authentication:Audience"];
if (string.IsNullOrWhiteSpace(issuer) ||
    !Uri.TryCreate(issuer, UriKind.Absolute, out var issuerUri) ||
    issuerUri.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("Authentication:Issuer must be an absolute HTTPS URL.");
}

if (string.IsNullOrWhiteSpace(audience))
{
    throw new InvalidOperationException("Authentication:Audience must be configured.");
}

var signingKey = builder.Configuration["Authentication:SigningKey"];
var tokenValidationParameters = new TokenValidationParameters
{
    ValidateIssuer = true,
    ValidIssuer = issuer,
    ValidateAudience = true,
    ValidAudience = audience,
    ValidateLifetime = true,
    RequireExpirationTime = true,
    RequireSignedTokens = true,
    ValidateIssuerSigningKey = true,
    ClockSkew = TimeSpan.Zero
};

if (!string.IsNullOrWhiteSpace(signingKey))
{
    byte[] signingKeyBytes;
    try
    {
        signingKeyBytes = Convert.FromBase64String(signingKey);
    }
    catch (FormatException exception)
    {
        throw new InvalidOperationException("Authentication:SigningKey must be a base64-encoded key.", exception);
    }

    if (signingKeyBytes.Length < 32)
    {
        throw new InvalidOperationException("Authentication:SigningKey must contain at least 256 bits.");
    }

    tokenValidationParameters.IssuerSigningKey = new SymmetricSecurityKey(signingKeyBytes);
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = true;
        options.TokenValidationParameters = tokenValidationParameters;

        if (string.IsNullOrWhiteSpace(signingKey))
        {
            options.Authority = issuer;
        }

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var subjects = context.Principal?.FindAll("sub").ToArray() ?? [];
                if (subjects.Length != 1 || string.IsNullOrWhiteSpace(subjects[0].Value))
                {
                    context.Fail("The access token must contain exactly one non-empty subject.");
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IProviderConsentRepository, ProviderConsentRepository>();
builder.Services.AddScoped<ProviderConsentService>();
builder.Services.AddScoped<IProviderConsentGate>(serviceProvider =>
    serviceProvider.GetRequiredService<ProviderConsentService>());
builder.Services.AddHttpClient("OpenAI", client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddLearningPersistence(builder.Configuration.GetConnectionString("PersonalLearning"));
builder.Services.AddSingleton<ISchedulingEngine>(_ => new FsrsSchedulingEngine(
    builder.Configuration.GetValue<double?>("Scheduling:DesiredRetention")
        ?? FsrsSchedulingEngine.DefaultDesiredRetention));
builder.Services.AddScoped<ILearningSourceRepository, LearningSourceRepository>();
builder.Services.AddScoped<LearningSourceService>();
builder.Services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
builder.Services.AddScoped<KnowledgeExtractionValidator>();
builder.Services.AddScoped<KnowledgeAutoAcceptancePolicy>();
builder.Services.AddScoped<KnowledgeProcessingService>();
builder.Services.AddScoped<KnowledgeReviewService>();
if (ResolveEnabledOpenAiConfiguration(
    builder.Configuration,
    "KnowledgeProcessing",
    OpenAiKnowledgeProcessor.Model,
    out var knowledgeModel) is { } openAiKnowledgeConfiguration)
{
    var openAiApiKey = openAiKnowledgeConfiguration["ApiKey"] ?? string.Empty;
    var openAiOptions = new OpenAiKnowledgeProcessorOptions(
        openAiKnowledgeConfiguration.GetValue<bool>("DataTransmissionApproved"),
        openAiKnowledgeConfiguration.GetValue<bool>("ProviderControlsVerified"),
        openAiKnowledgeConfiguration.GetValue<int?>("MaxInputBytes") ?? 0,
        openAiKnowledgeConfiguration.GetValue<int?>("MaxOutputTokens") ?? 0,
        openAiKnowledgeConfiguration.GetValue<int?>("MaxRequestBytes") ?? 0,
        openAiKnowledgeConfiguration.GetValue<int?>("MaxResponseBytes") ?? 0,
        openAiKnowledgeConfiguration.GetValue<int?>("MaxRequestsPerProcess") ?? 0,
        openAiKnowledgeConfiguration.GetValue<int?>("MaxRetries") ?? -1,
        openAiKnowledgeConfiguration.GetValue<int?>("RequestTimeoutSeconds") ?? 0,
        knowledgeModel);
    openAiOptions.Validate(openAiApiKey);
    builder.Services.AddSingleton<IKnowledgeProcessor>(serviceProvider =>
        new OpenAiKnowledgeProcessor(
            serviceProvider.GetRequiredService<IHttpClientFactory>()
                .CreateClient("OpenAI"),
            openAiApiKey,
            openAiOptions));
}
else
{
    builder.Services.AddSingleton<IKnowledgeProcessor, UnavailableKnowledgeProcessor>();
}
builder.Services.AddScoped<IRetrievalItemRepository, RetrievalItemRepository>();
builder.Services.AddScoped<IReviewPreferencesRepository, ReviewPreferencesRepository>();
builder.Services.AddScoped(serviceProvider => new ReviewPreferencesService(
    serviceProvider.GetRequiredService<ICurrentUser>(),
    serviceProvider.GetRequiredService<IReviewPreferencesRepository>(),
    builder.Configuration.GetValue<double?>("Scheduling:DesiredRetention")
        ?? FsrsSchedulingEngine.DefaultDesiredRetention));
builder.Services.AddScoped<ISchedulingStateRepository, RetrievalItemSchedulingStateRepository>();
builder.Services.AddScoped<RetrievalItemSchedulingService>();
builder.Services.AddScoped<ReviewSelectionPolicy>();
builder.Services.AddScoped<IProgressDashboardRepository, ProgressDashboardRepository>();
builder.Services.AddScoped<ProgressDashboardService>();
builder.Services.AddScoped<IReviewSessionRepository, ReviewSessionRepository>();
builder.Services.AddScoped<ReviewSessionService>();
builder.Services.AddScoped<AnswerEvaluationValidator>();
if (ResolveEnabledOpenAiConfiguration(
    builder.Configuration,
    "ReviewEvaluation",
    OpenAiAnswerEvaluator.Model,
    out var reviewEvaluationModel) is { } openAiAnswerEvaluationConfiguration)
{
    var openAiApiKey = openAiAnswerEvaluationConfiguration["ApiKey"] ?? string.Empty;
    var openAiOptions = new OpenAiAnswerEvaluatorOptions(
        openAiAnswerEvaluationConfiguration.GetValue<bool>("DataTransmissionApproved"),
        openAiAnswerEvaluationConfiguration.GetValue<bool>("ProviderControlsVerified"),
        openAiAnswerEvaluationConfiguration.GetValue<int?>("MaxInputBytes") ?? 0,
        openAiAnswerEvaluationConfiguration.GetValue<int?>("MaxOutputTokens") ?? 0,
        openAiAnswerEvaluationConfiguration.GetValue<int?>("MaxRequestBytes") ?? 0,
        openAiAnswerEvaluationConfiguration.GetValue<int?>("MaxResponseBytes") ?? 0,
        openAiAnswerEvaluationConfiguration.GetValue<int?>("MaxRequestsPerProcess") ?? 0,
        openAiAnswerEvaluationConfiguration.GetValue<int?>("MaxRetries") ?? -1,
        openAiAnswerEvaluationConfiguration.GetValue<int?>("RequestTimeoutSeconds") ?? 0,
        reviewEvaluationModel);
    openAiOptions.Validate(openAiApiKey);
    builder.Services.AddHttpClient("OpenAIAnswerEvaluation", client =>
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
    });
    builder.Services.AddSingleton<IAnswerEvaluator>(serviceProvider =>
        new OpenAiAnswerEvaluator(
            serviceProvider.GetRequiredService<IHttpClientFactory>()
                .CreateClient("OpenAIAnswerEvaluation"),
            openAiApiKey,
            openAiOptions));
}
else
{
    builder.Services.AddSingleton<IAnswerEvaluator, UnavailableAnswerEvaluator>();
}
builder.Services.AddScoped<RetrievalItemGenerationValidator>();
builder.Services.AddScoped<RetrievalItemGenerationService>();
builder.Services.AddScoped<RetrievalItemManagementService>();
if (ResolveEnabledOpenAiConfiguration(
    builder.Configuration,
    "RetrievalItemGeneration",
    OpenAiRetrievalItemGenerator.Model,
    out var retrievalModel) is { } openAiRetrievalConfiguration)
{
    var openAiApiKey = openAiRetrievalConfiguration["ApiKey"] ?? string.Empty;
    var openAiOptions = new OpenAiRetrievalItemGeneratorOptions(
        openAiRetrievalConfiguration.GetValue<bool>("DataTransmissionApproved"),
        openAiRetrievalConfiguration.GetValue<bool>("ProviderControlsVerified"),
        openAiRetrievalConfiguration.GetValue<int?>("MaxInputBytes") ?? 0,
        openAiRetrievalConfiguration.GetValue<int?>("MaxOutputTokens") ?? 0,
        openAiRetrievalConfiguration.GetValue<int?>("MaxRequestBytes") ?? 0,
        openAiRetrievalConfiguration.GetValue<int?>("MaxResponseBytes") ?? 0,
        openAiRetrievalConfiguration.GetValue<int?>("MaxRequestsPerProcess") ?? 0,
        openAiRetrievalConfiguration.GetValue<int?>("MaxRetries") ?? -1,
        openAiRetrievalConfiguration.GetValue<int?>("RequestTimeoutSeconds") ?? 0,
        retrievalModel);
    openAiOptions.Validate(openAiApiKey);
    builder.Services.AddSingleton<IRetrievalItemGenerator>(serviceProvider =>
        new OpenAiRetrievalItemGenerator(
            serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("OpenAI"),
            openAiApiKey,
            openAiOptions));
}
else
{
    builder.Services.AddSingleton<IRetrievalItemGenerator, UnavailableRetrievalItemGenerator>();
}

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }))
    .AllowAnonymous();

var api = app.MapGroup("/api/v1");
api.MapGet("/me", (ICurrentUser currentUser) =>
    TypedResults.Ok(new CurrentUserResponse(currentUser.Subject)));
api.MapLearningSources();
api.MapKnowledge();
api.MapRetrievalItems();
api.MapReviewSessions();
api.MapReviewPreferences();
api.MapProviderConsent();
api.MapDashboard();

app.Run();

static IConfigurationSection? ResolveEnabledOpenAiConfiguration(
    IConfiguration configuration,
    string workflowName,
    string defaultModel,
    out string resolvedModel)
{
    var workflowSection = configuration.GetSection(workflowName);
    var configuredProvider = workflowSection["Provider"];
    var provider = configuredProvider ?? "OpenAI";
    var openAiSection = workflowSection.GetSection("OpenAI");

    var isSelectedProviderEnabled = !string.IsNullOrWhiteSpace(provider) &&
        workflowSection.GetSection(provider).GetValue<bool>("Enabled");
    var isAnyWorkflowActivationSet =
        openAiSection.GetValue<bool>("Enabled") ||
        workflowSection.GetValue<bool>("Enabled") ||
        isSelectedProviderEnabled;

    if (!string.Equals(provider, "OpenAI", StringComparison.OrdinalIgnoreCase))
    {
        if (isAnyWorkflowActivationSet)
        {
            throw new InvalidOperationException(
                $"Unsupported AI provider configured for '{workflowName}'. Only 'OpenAI' is supported.");
        }

        resolvedModel = defaultModel;
        return null;
    }

    if (!openAiSection.GetValue<bool>("Enabled"))
    {
        resolvedModel = defaultModel;
        return null;
    }

    resolvedModel = openAiSection["Model"] ?? workflowSection["Model"] ?? defaultModel;
    return openAiSection;
}

public partial class Program
{
}
