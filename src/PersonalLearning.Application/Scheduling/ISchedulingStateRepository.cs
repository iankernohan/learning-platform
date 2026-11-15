namespace PersonalLearning.Application.Scheduling;

public interface ISchedulingStateRepository
{
    Task<SchedulingState?> ReviewAndUpdateAsync(
        Guid retrievalItemId,
        string userId,
        Func<SchedulingState, SchedulingState> review,
        CancellationToken cancellationToken);
}
