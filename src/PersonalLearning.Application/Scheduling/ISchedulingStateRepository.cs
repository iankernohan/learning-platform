namespace PersonalLearning.Application.Scheduling;

public interface ISchedulingStateRepository
{
    Task<SchedulingState?> FindByItemAndUserAsync(
        Guid retrievalItemId,
        string userId,
        CancellationToken cancellationToken);

    Task<SchedulingState?> UpdateByItemAndUserAsync(
        Guid retrievalItemId,
        string userId,
        SchedulingState state,
        CancellationToken cancellationToken);
}
