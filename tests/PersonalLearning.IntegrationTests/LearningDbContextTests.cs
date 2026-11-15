using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalLearning.Infrastructure.Persistence;

namespace PersonalLearning.IntegrationTests;

[Collection(IntegrationTestCollections.Name)]
public class LearningDbContextTests
{
    private const string ConnectionString = "Host=localhost;Database=learning_test;Username=test";

    [Fact]
    public void RuntimeRegistrationConfiguresPostgresWithoutConnecting()
    {
        using var services = new ServiceCollection()
            .AddLearningPersistence(ConnectionString)
            .BuildServiceProvider();
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LearningDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Equal(ConnectionString, context.Database.GetConnectionString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void RuntimeRegistrationRejectsMissingConfigurationWhenResolved(string? connectionString)
    {
        using var services = new ServiceCollection()
            .AddLearningPersistence(connectionString)
            .BuildServiceProvider();
        using var scope = services.CreateScope();

        var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<LearningDbContext>());
        Assert.Contains("ConnectionStrings__PersonalLearning", error.Message);
    }

    [Fact]
    public void DesignTimeFactoryUsesEnvironmentConfiguration()
    {
        const string variable = "ConnectionStrings__PersonalLearning";
        var original = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, null);
            Assert.Throws<InvalidOperationException>(() => new LearningDbContextFactory().CreateDbContext([]));

            Environment.SetEnvironmentVariable(variable, ConnectionString);
            using var context = new LearningDbContextFactory().CreateDbContext([]);
            Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
            Assert.Equal(ConnectionString, context.Database.GetConnectionString());
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, original);
        }
    }
}
