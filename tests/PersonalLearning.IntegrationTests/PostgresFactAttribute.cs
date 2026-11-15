namespace PersonalLearning.IntegrationTests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ConnectionStrings__PersonalLearning")))
        {
            Skip = "Set ConnectionStrings__PersonalLearning to run PostgreSQL integration tests.";
        }
    }
}
