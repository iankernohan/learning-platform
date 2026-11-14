using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace PersonalLearning.Infrastructure.Persistence;

public static class PersistenceConfiguration
{
    public static IServiceCollection AddLearningPersistence(this IServiceCollection services, string? connectionString)
    {
        return services.AddDbContext<LearningDbContext>(options => Configure(options, connectionString));
    }

    internal static void Configure(DbContextOptionsBuilder options, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Set the ConnectionStrings__PersonalLearning environment variable.");
        }

        options.UseNpgsql(connectionString);
    }
}
