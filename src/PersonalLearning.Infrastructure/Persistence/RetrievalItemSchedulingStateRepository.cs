using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemSchedulingStateRepository(LearningDbContext dbContext) : ISchedulingStateRepository
{
    public async Task<SchedulingState?> FindByItemAndUserAsync(
        Guid retrievalItemId,
        string userId,
        CancellationToken cancellationToken)
    {
        var state = await dbContext.RetrievalItemSchedulingStates
            .AsNoTracking()
            .Where(state =>
                state.RetrievalItemId == retrievalItemId &&
                dbContext.RetrievalItems.Any(item =>
                    item.Id == state.RetrievalItemId && item.UserId == userId))
            .SingleOrDefaultAsync(cancellationToken);

        return state?.ToSchedulingState();
    }

    public async Task<SchedulingState?> UpdateByItemAndUserAsync(
        Guid retrievalItemId,
        string userId,
        SchedulingState state,
        CancellationToken cancellationToken)
    {
        var current = await dbContext.RetrievalItemSchedulingStates
            .Where(current =>
                current.RetrievalItemId == retrievalItemId &&
                dbContext.RetrievalItems.Any(item =>
                    item.Id == current.RetrievalItemId && item.UserId == userId))
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null)
        {
            return null;
        }

        current.SetState(state);
        await dbContext.SaveChangesAsync(cancellationToken);
        return current.ToSchedulingState();
    }
}
