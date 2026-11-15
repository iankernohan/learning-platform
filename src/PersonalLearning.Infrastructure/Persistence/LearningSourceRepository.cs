using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class LearningSourceRepository(LearningDbContext dbContext) : ILearningSourceRepository
{
    public async Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken)
    {
        await dbContext.LearningSources.AddAsync(learningSource, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<LearningSourcePage> ListByUserAsync(
        string userId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var userSources = dbContext.LearningSources
            .AsNoTracking()
            .Where(source => source.UserId == userId);

        var totalCount = await userSources.LongCountAsync(cancellationToken);
        var items = await userSources
            .OrderByDescending(source => source.CreatedAt)
            .ThenByDescending(source => source.Id)
            .Skip(offset)
            .Take(limit)
            .ToArrayAsync(cancellationToken);

        return new LearningSourcePage(items, offset, limit, totalCount);
    }
}
