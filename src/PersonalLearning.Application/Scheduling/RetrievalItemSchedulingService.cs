using PersonalLearning.Application.Identity;

namespace PersonalLearning.Application.Scheduling;

public sealed class RetrievalItemSchedulingService(
    ICurrentUser currentUser,
    ISchedulingEngine schedulingEngine,
    ISchedulingStateRepository schedulingStateRepository)
{
    public async Task<SchedulingState?> ReviewAsync(
        Guid retrievalItemId,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        CancellationToken cancellationToken)
    {
        var state = await schedulingStateRepository.FindByItemAndUserAsync(
            retrievalItemId,
            currentUser.Subject,
            cancellationToken);
        if (state is null)
        {
            return null;
        }

        var updatedState = schedulingEngine.Review(state, rating, reviewedAt);
        return await schedulingStateRepository.UpdateByItemAndUserAsync(
            retrievalItemId,
            currentUser.Subject,
            updatedState,
            cancellationToken);
    }
}
