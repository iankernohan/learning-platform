using Microsoft.EntityFrameworkCore;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningDbContext(DbContextOptions<LearningDbContext> options) : DbContext(options);
