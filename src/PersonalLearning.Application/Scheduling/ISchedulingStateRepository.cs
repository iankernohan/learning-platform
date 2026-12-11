namespace PersonalLearning.Application.Scheduling;

public interface ISchedulingStateRepository
{
    Task<SchedulingState?> ReviewAndUpdateAsync(
        Guid retrievalItemId,
        string userId,
        Func<SchedulingState, SchedulingState> review,
        CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, SchedulingState>> GetByRetrievalItemIdsAsync(
        IReadOnlyCollection<Guid> retrievalItemIds,
        string userId,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, SchedulingState>>(
            new Dictionary<Guid, SchedulingState>());
}
