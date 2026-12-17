using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using PersonalLearning.Api.Identity;
using PersonalLearning.Api.AiConsent;
using PersonalLearning.Api.ImageTextExtraction;
using PersonalLearning.Api.Knowledge;
using PersonalLearning.Api.LearningSources;
using PersonalLearning.Api.Notifications;
using PersonalLearning.Api.Operations;
using PersonalLearning.Api.RetrievalItems;
using PersonalLearning.Api.Dashboard;
using PersonalLearning.Api.ReviewPreferences;
using PersonalLearning.Api.ReviewSessions;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.ImageTextExtraction;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Dashboard;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.ImageTextExtraction;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.Notifications;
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
if (builder.Environment.IsProduction() && !string.IsNullOrWhiteSpace(signingKey))
{
    throw new InvalidOperationException(
        "Authentication:SigningKey cannot be configured in Production. Use asymmetric JWKS discovery from Authentication:Issuer.");
}

var forwardedHeadersSettings = OperationalConfiguration.ParseForwardedHeadersSettings(builder.Configuration);
var healthCheckSettings = OperationalConfiguration.ParseHealthCheckSettings(builder.Configuration);
var openApiSettings = OperationalConfiguration.ParseOpenApiSettings(builder.Configuration, builder.Environment);
var corsSettings = OperationalConfiguration.ParseCorsSettings(builder.Configuration, builder.Environment);
var connectionString = builder.Configuration.GetConnectionString("PersonalLearning");
var workflowSummaries = new List<WorkflowStartupSummary>(capacity: 4);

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
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<SanitizedExceptionHandler>();
if (openApiSettings.Enabled)
{
    builder.Services.AddOpenApi();
}

if (corsSettings.AllowedOrigins.Count > 0)
{
    builder.Services.AddCors(options =>
    {
        options.AddPolicy(OperationalConfiguration.CorsPolicyName, policy =>
        {
            policy
                .WithOrigins(corsSettings.AllowedOrigins.ToArray())
                .WithMethods("GET", "POST", "PATCH", "PUT", "DELETE")
                .WithHeaders("Authorization", "Content-Type");
        });
    });
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
    OperationalConfiguration.ApplyForwardedHeadersOptions(options, forwardedHeadersSettings));
builder.Services.AddSingleton(healthCheckSettings);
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
builder.Services.AddLearningPersistence(connectionString);
builder.Services.AddSingleton<ISchedulingEngine>(_ => new FsrsSchedulingEngine(
    builder.Configuration.GetValue<double?>("Scheduling:DesiredRetention")
        ?? FsrsSchedulingEngine.DefaultDesiredRetention));
builder.Services.AddScoped<ILearningSourceRepository, LearningSourceRepository>();
builder.Services.AddScoped<LearningSourceService>();
builder.Services.AddScoped<CaptureAndProcessService>();
builder.Services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
builder.Services.AddScoped<KnowledgeExtractionNormalizer>();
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
    workflowSummaries.Add(new WorkflowStartupSummary("KnowledgeProcessing", true, "OpenAI", knowledgeModel));
}
else
{
    builder.Services.AddSingleton<IKnowledgeProcessor, UnavailableKnowledgeProcessor>();
    workflowSummaries.Add(new WorkflowStartupSummary("KnowledgeProcessing", false, "Unavailable", "none"));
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
builder.Services.AddScoped<PedagogicalAnswerEvaluationValidator>();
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
    workflowSummaries.Add(new WorkflowStartupSummary("ReviewEvaluation", true, "OpenAI", reviewEvaluationModel));
}
else
{
    builder.Services.AddSingleton<IAnswerEvaluator, UnavailableAnswerEvaluator>();
    workflowSummaries.Add(new WorkflowStartupSummary("ReviewEvaluation", false, "Unavailable", "none"));
}
builder.Services.AddSingleton<PersonalLearning.Application.Ai.SourceEvidenceGrounder>();
builder.Services.AddScoped<RetrievalItemGenerationNormalizer>();
builder.Services.AddScoped<RetrievalItemGenerationValidator>();
builder.Services.AddScoped<PedagogicalRetrievalItemGenerationValidator>();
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
    workflowSummaries.Add(new WorkflowStartupSummary("RetrievalItemGeneration", true, "OpenAI", retrievalModel));
}
else
{
    builder.Services.AddSingleton<IRetrievalItemGenerator, UnavailableRetrievalItemGenerator>();
    workflowSummaries.Add(new WorkflowStartupSummary("RetrievalItemGeneration", false, "Unavailable", "none"));
}

var imageExtractionSection = builder.Configuration.GetSection("ImageTextExtraction");
var imageExtractionOptions = new ImageTextExtractionOptions(
    imageExtractionSection.GetValue<int?>("MaxImageBytes") ?? ImageTextExtractionOptions.DefaultMaxImageBytes,
    imageExtractionSection.GetValue<int?>("MaxPagesPerBatch") ?? ImageTextExtractionOptions.DefaultMaxPagesPerBatch);
builder.Services.AddSingleton(imageExtractionOptions);
builder.Services.AddSingleton<ImageTextMarkdownNormalizer>();
builder.Services.AddSingleton<ImageFileValidator>();
builder.Services.AddScoped<ImageTextExtractionService>();
if (ResolveEnabledOpenAiConfiguration(
    builder.Configuration,
    "ImageTextExtraction",
    OpenAiImageTextExtractor.Model,
    out var imageExtractionModel) is { } openAiImageExtractionConfiguration)
{
    var openAiApiKey = openAiImageExtractionConfiguration["ApiKey"] ?? string.Empty;
    var openAiOptions = new OpenAiImageTextExtractorOptions(
        openAiImageExtractionConfiguration.GetValue<bool>("DataTransmissionApproved"),
        openAiImageExtractionConfiguration.GetValue<bool>("ProviderControlsVerified"),
        openAiImageExtractionConfiguration.GetValue<int?>("MaxInputBytes") ?? imageExtractionOptions.MaxImageBytes,
        openAiImageExtractionConfiguration.GetValue<int?>("MaxOutputTokens") ?? 0,
        openAiImageExtractionConfiguration.GetValue<int?>("MaxRequestBytes") ?? 0,
        openAiImageExtractionConfiguration.GetValue<int?>("MaxResponseBytes") ?? 0,
        openAiImageExtractionConfiguration.GetValue<int?>("MaxRequestsPerProcess") ?? 0,
        openAiImageExtractionConfiguration.GetValue<int?>("MaxRetries") ?? -1,
        openAiImageExtractionConfiguration.GetValue<int?>("RequestTimeoutSeconds") ?? 0,
        imageExtractionModel,
        openAiImageExtractionConfiguration["DefaultReasoningEffort"]
            ?? OpenAiImageTextExtractor.DefaultReasoningEffortValue,
        openAiImageExtractionConfiguration["HighAccuracyReasoningEffort"]
            ?? OpenAiImageTextExtractor.DefaultHighAccuracyReasoningEffortValue,
        openAiImageExtractionConfiguration["ImageDetail"]
            ?? OpenAiImageTextExtractor.DefaultImageDetailValue);
    openAiOptions.Validate(openAiApiKey);
    builder.Services.AddSingleton<IImageTextExtractor>(serviceProvider =>
        new OpenAiImageTextExtractor(
            serviceProvider.GetRequiredService<IHttpClientFactory>()
                .CreateClient("OpenAI"),
            openAiApiKey,
            openAiOptions));
    workflowSummaries.Add(new WorkflowStartupSummary("ImageTextExtraction", true, "OpenAI", imageExtractionModel));
}
else
{
    builder.Services.AddSingleton<IImageTextExtractor, UnavailableImageTextExtractor>();
    workflowSummaries.Add(new WorkflowStartupSummary("ImageTextExtraction", false, "Unavailable", "none"));
}

builder.Services.AddScoped<IReviewReminderDispatchRepository, ReviewReminderDispatchRepository>();
builder.Services.AddScoped<ReviewReminderDispatchService>();
var webPushSection = builder.Configuration.GetSection("WebPush");
var webPushOptions = new WebPushOptions(
    webPushSection.GetValue<bool>("Enabled"),
    webPushSection["Subject"],
    webPushSection["PublicKey"],
    webPushSection["PrivateKey"]);
webPushOptions.Validate();
builder.Services.AddSingleton(webPushOptions);
builder.Services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
builder.Services.AddScoped<PushSubscriptionService>();

var remindersSection = builder.Configuration.GetSection("ReviewReminders");
var remindersEnabled = remindersSection.GetValue<bool>("Enabled");
var reminderReviewUrlText = remindersSection["ReviewAppUrl"];
Uri reminderReviewUrl;
if (string.IsNullOrWhiteSpace(reminderReviewUrlText))
{
    if (remindersEnabled || webPushOptions.Enabled)
    {
        throw new InvalidOperationException(
            "ReviewReminders:ReviewAppUrl must be configured when ReviewReminders:Enabled or WebPush:Enabled is true.");
    }

    reminderReviewUrl = new Uri("https://localhost/?view=review");
}
else if (!Uri.TryCreate(reminderReviewUrlText, UriKind.Absolute, out reminderReviewUrl!) ||
    (reminderReviewUrl.Scheme != Uri.UriSchemeHttps &&
     (!builder.Environment.IsDevelopment() || reminderReviewUrl.Scheme != Uri.UriSchemeHttp)))
{
    throw new InvalidOperationException(
        "ReviewReminders:ReviewAppUrl must be an absolute HTTPS URL (HTTP allowed only in Development).");
}

builder.Services.AddSingleton(new ReviewReminderDispatchOptions(reminderReviewUrl));
if (remindersEnabled)
{
    var smtpSection = remindersSection.GetSection("Smtp");
    var smtpOptions = new SmtpReviewReminderOptions(
        smtpSection["Host"] ?? string.Empty,
        smtpSection.GetValue<int?>("Port") ?? 587,
        smtpSection["FromAddress"] ?? string.Empty,
        smtpSection["Username"],
        smtpSection["Password"],
        smtpSection.GetValue<bool?>("EnableSsl") ?? true,
        smtpSection.GetValue<int?>("TimeoutMilliseconds") ?? 15_000);
    smtpOptions.Validate();
    builder.Services.AddSingleton<IReviewReminderSender>(new SmtpReviewReminderSender(smtpOptions));
}
else
{
    builder.Services.AddSingleton<IReviewReminderSender, UnavailableReviewReminderSender>();
}

if (webPushOptions.IsConfigured)
{
    builder.Services.AddHttpClient<IWebPushReminderSender, LibWebPushReminderSender>(client =>
    {
        client.Timeout = LibWebPushReminderSender.DefaultTimeout;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false
    });
}
else
{
    builder.Services.AddSingleton<IWebPushReminderSender, UnavailableWebPushReminderSender>();
}

var app = builder.Build();

var operationalLogger = app.Services.GetRequiredService<ILoggerFactory>()
    .CreateLogger(OperationalLogging.CategoryName);
OperationalLogging.LogStartupConfiguration(
    operationalLogger,
    app.Environment.EnvironmentName,
    string.IsNullOrWhiteSpace(signingKey) ? "AsymmetricJwks" : "LocalSigningKey",
    !string.IsNullOrWhiteSpace(connectionString),
    forwardedHeadersSettings.ForwardLimit,
    forwardedHeadersSettings.TrustAnyProxy,
    forwardedHeadersSettings.KnownProxies.Count,
    forwardedHeadersSettings.KnownNetworks.Count,
    openApiSettings.Enabled,
    corsSettings.AllowedOrigins.Count);
foreach (var workflow in workflowSummaries)
{
    OperationalLogging.LogStartupWorkflowConfiguration(
        operationalLogger,
        workflow.Workflow,
        workflow.Enabled,
        workflow.Provider,
        workflow.Model);
}

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(new ExceptionHandlerOptions
    {
        SuppressDiagnosticsCallback = static _ => true
    });
    app.UseHsts();
}

if (corsSettings.AllowedOrigins.Count > 0)
{
    app.UseCors(OperationalConfiguration.CorsPolicyName);
}

app.UseAuthentication();
app.UseAuthorization();

if (openApiSettings.Enabled)
{
    app.MapOpenApi()
        .AllowAnonymous();
}
else
{
    app.MapGet("/openapi/{documentName}.json", () => TypedResults.NotFound())
        .AllowAnonymous();
}

app.MapHealthEndpoints();

var api = app.MapGroup("/api/v1");
api.MapGet("/me", (ICurrentUser currentUser) =>
    TypedResults.Ok(new CurrentUserResponse(currentUser.Subject)))
    .Produces<CurrentUserResponse>(StatusCodes.Status200OK);
api.MapLearningSources();
api.MapKnowledge();
api.MapRetrievalItems();
api.MapReviewSessions();
api.MapReviewPreferences();
api.MapReviewReminders();
api.MapPushSubscriptions();
api.MapProviderConsent();
api.MapDashboard();
api.MapImageTextExtraction();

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
