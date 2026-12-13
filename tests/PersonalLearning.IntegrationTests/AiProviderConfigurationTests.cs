using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PersonalLearning.Application.ImageTextExtraction;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Infrastructure.Knowledge;
using PersonalLearning.Infrastructure.RetrievalItems;
using PersonalLearning.Infrastructure.ReviewSessions;

namespace PersonalLearning.IntegrationTests;

public sealed class AiProviderConfigurationTests
{
    [Fact]
    public void DefaultsToUnavailableProvidersWhenWorkflowsAreNotEnabled()
    {
        using var factory = new ConfiguredApiFactory(new Dictionary<string, string?>());

        using var scope = factory.Services.CreateScope();
        Assert.IsType<UnavailableKnowledgeProcessor>(scope.ServiceProvider.GetRequiredService<IKnowledgeProcessor>());
        Assert.IsType<UnavailableRetrievalItemGenerator>(scope.ServiceProvider.GetRequiredService<IRetrievalItemGenerator>());
        Assert.IsType<UnavailableAnswerEvaluator>(scope.ServiceProvider.GetRequiredService<IAnswerEvaluator>());
        Assert.IsType<UnavailableImageTextExtractor>(scope.ServiceProvider.GetRequiredService<IImageTextExtractor>());
    }

    [Fact]
    public void RemainsDisabledWhenProviderIsUnsupportedOrModelIsInvalidWhileEnabledIsFalse()
    {
        using var factory = new ConfiguredApiFactory(new Dictionary<string, string?>
        {
            ["KnowledgeProcessing:Provider"] = "Anthropic",
            ["KnowledgeProcessing:OpenAI:Enabled"] = "false",
            ["KnowledgeProcessing:OpenAI:Model"] = "bad model!",
            ["RetrievalItemGeneration:Provider"] = "Anthropic",
            ["RetrievalItemGeneration:Anthropic:Enabled"] = "false",
            ["ReviewEvaluation:Provider"] = "",
            ["ReviewEvaluation:OpenAI:Model"] = ""
        });

        using var scope = factory.Services.CreateScope();
        Assert.IsType<UnavailableKnowledgeProcessor>(scope.ServiceProvider.GetRequiredService<IKnowledgeProcessor>());
        Assert.IsType<UnavailableRetrievalItemGenerator>(scope.ServiceProvider.GetRequiredService<IRetrievalItemGenerator>());
        Assert.IsType<UnavailableAnswerEvaluator>(scope.ServiceProvider.GetRequiredService<IAnswerEvaluator>());
    }

    [Fact]
    public void WiresOpenAiWorkflowsWithDefaultModelWhenEnabledAndModelOmitted()
    {
        var settings = new Dictionary<string, string?>();
        AddValidOpenAiSettings(settings, "KnowledgeProcessing");
        AddValidOpenAiSettings(settings, "RetrievalItemGeneration");
        AddValidOpenAiSettings(settings, "ReviewEvaluation");

        using var factory = new ConfiguredApiFactory(settings);
        using var scope = factory.Services.CreateScope();

        var processor = Assert.IsType<OpenAiKnowledgeProcessor>(
            scope.ServiceProvider.GetRequiredService<IKnowledgeProcessor>());
        var generator = Assert.IsType<OpenAiRetrievalItemGenerator>(
            scope.ServiceProvider.GetRequiredService<IRetrievalItemGenerator>());
        var evaluator = Assert.IsType<OpenAiAnswerEvaluator>(
            scope.ServiceProvider.GetRequiredService<IAnswerEvaluator>());

        Assert.Equal(OpenAiKnowledgeProcessor.Model, processor.ConfiguredModel);
        Assert.Equal(OpenAiRetrievalItemGenerator.Model, generator.ConfiguredModel);
        Assert.Equal(OpenAiAnswerEvaluator.Model, evaluator.ConfiguredModel);
    }

    [Fact]
    public void WiresOpenAiWorkflowsWithConfiguredModelsAndCaseInsensitiveProvider()
    {
        var settings = new Dictionary<string, string?>
        {
            ["KnowledgeProcessing:Provider"] = "openai",
            ["KnowledgeProcessing:OpenAI:Model"] = "gpt-6.1-knowledge",
            ["RetrievalItemGeneration:Provider"] = "OpenAI",
            ["RetrievalItemGeneration:Model"] = "gpt-6.1-retrieval",
            ["ReviewEvaluation:Provider"] = "OPENAI",
            ["ReviewEvaluation:OpenAI:Model"] = "gpt-6.1-eval_v2"
        };
        AddValidOpenAiSettings(settings, "KnowledgeProcessing");
        AddValidOpenAiSettings(settings, "RetrievalItemGeneration");
        AddValidOpenAiSettings(settings, "ReviewEvaluation");

        using var factory = new ConfiguredApiFactory(settings);
        using var scope = factory.Services.CreateScope();

        var processor = Assert.IsType<OpenAiKnowledgeProcessor>(
            scope.ServiceProvider.GetRequiredService<IKnowledgeProcessor>());
        var generator = Assert.IsType<OpenAiRetrievalItemGenerator>(
            scope.ServiceProvider.GetRequiredService<IRetrievalItemGenerator>());
        var evaluator = Assert.IsType<OpenAiAnswerEvaluator>(
            scope.ServiceProvider.GetRequiredService<IAnswerEvaluator>());

        Assert.Equal("gpt-6.1-knowledge", processor.ConfiguredModel);
        Assert.Equal("gpt-6.1-retrieval", generator.ConfiguredModel);
        Assert.Equal("gpt-6.1-eval_v2", evaluator.ConfiguredModel);
    }

    [Theory]
    [InlineData("KnowledgeProcessing", "Anthropic", "Anthropic:Enabled")]
    [InlineData("KnowledgeProcessing", "Anthropic", "OpenAI:Enabled")]
    [InlineData("KnowledgeProcessing", "", "OpenAI:Enabled")]
    [InlineData("KnowledgeProcessing", "OpenAI ", "OpenAI:Enabled")]
    [InlineData("RetrievalItemGeneration", "Anthropic", "Anthropic:Enabled")]
    [InlineData("RetrievalItemGeneration", "Anthropic", "OpenAI:Enabled")]
    [InlineData("ReviewEvaluation", "Anthropic", "Anthropic:Enabled")]
    [InlineData("ReviewEvaluation", "Anthropic", "OpenAI:Enabled")]
    public void FailsClosedAtStartupWhenEnabledWithUnsupportedProvider(
        string workflow,
        string provider,
        string enabledSubKey)
    {
        var settings = new Dictionary<string, string?>
        {
            [$"{workflow}:Provider"] = provider,
            [$"{workflow}:{enabledSubKey}"] = "true"
        };
        if (enabledSubKey == "OpenAI:Enabled")
        {
            AddValidOpenAiSettings(settings, workflow);
        }

        using var factory = new ConfiguredApiFactory(settings);
        Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
    }

    [Theory]
    [InlineData("KnowledgeProcessing", "")]
    [InlineData("KnowledgeProcessing", "   ")]
    [InlineData("KnowledgeProcessing", "gpt-6 luna")]
    [InlineData("KnowledgeProcessing", "gpt-6/luna")]
    [InlineData("RetrievalItemGeneration", "")]
    [InlineData("RetrievalItemGeneration", "gpt-6\nluna")]
    [InlineData("ReviewEvaluation", "")]
    [InlineData("ReviewEvaluation", "gpt-6:luna")]
    public void FailsClosedAtStartupWhenEnabledWithInvalidModel(string workflow, string invalidModel)
    {
        var settings = new Dictionary<string, string?>
        {
            [$"{workflow}:Provider"] = "OpenAI",
            [$"{workflow}:OpenAI:Model"] = invalidModel
        };
        AddValidOpenAiSettings(settings, workflow);

        using var factory = new ConfiguredApiFactory(settings);
        Assert.Throws<InvalidOperationException>(() => _ = factory.Services);
    }

    private static void AddValidOpenAiSettings(IDictionary<string, string?> settings, string workflow)
    {
        settings[$"{workflow}:OpenAI:Enabled"] = "true";
        settings[$"{workflow}:OpenAI:ApiKey"] = "synthetic-test-key";
        settings[$"{workflow}:OpenAI:DataTransmissionApproved"] = "true";
        settings[$"{workflow}:OpenAI:ProviderControlsVerified"] = "true";
        settings[$"{workflow}:OpenAI:MaxInputBytes"] = "32768";
        settings[$"{workflow}:OpenAI:MaxOutputTokens"] = "2048";
        settings[$"{workflow}:OpenAI:MaxRequestBytes"] = "131072";
        settings[$"{workflow}:OpenAI:MaxResponseBytes"] = "131072";
        settings[$"{workflow}:OpenAI:MaxRequestsPerProcess"] = "10";
        settings[$"{workflow}:OpenAI:MaxRetries"] = "1";
        settings[$"{workflow}:OpenAI:RequestTimeoutSeconds"] = "5";
    }

    private sealed class ConfiguredApiFactory(IReadOnlyDictionary<string, string?> settings)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Issuer", "https://supabase.example.test/auth/v1");
            builder.UseSetting("Authentication:Audience", "authenticated");
            builder.UseSetting("Authentication:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ConnectionStrings:PersonalLearning", "Host=localhost;Database=learning_test;Username=test");

            foreach (var pair in settings)
            {
                builder.UseSetting(pair.Key, pair.Value);
            }
        }
    }
}
