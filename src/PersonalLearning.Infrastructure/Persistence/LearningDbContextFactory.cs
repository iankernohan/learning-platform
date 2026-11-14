using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningDbContextFactory : IDesignTimeDbContextFactory<LearningDbContext>
{
    public LearningDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LearningDbContext>();
        PersistenceConfiguration.Configure(options, Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning"));
        return new LearningDbContext(options.Options);
    }
}
