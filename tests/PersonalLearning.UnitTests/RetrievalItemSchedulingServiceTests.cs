using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.Scheduling;

public sealed class RetrievalItemSchedulingServiceTests
{
    [Fact]
    public async Task ReviewsAndPersistsTheStateForTheCurrentUser()
    {
        var itemId = Guid.NewGuid();
        var reviewedAt = DateTimeOffset.Parse("2026-01-02T00:00:00+00:00");
        var repository = new FakeSchedulingStateRepository(
            new SchedulingState(
                itemId,
                SchedulingCardState.New,
                null,
                null,
                null,
                reviewedAt.AddDays(-1),
                null));
        var service = new RetrievalItemSchedulingService(
            new FakeCurrentUser("owner"),
            new FsrsSchedulingEngine(),
            repository);

        var result = await service.ReviewAsync(itemId, SchedulingRating.Good, reviewedAt, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("owner", repository.UserId);
        Assert.Equal(result, repository.UpdatedState);
        Assert.Equal(reviewedAt, result.LastReview);
        Assert.Equal(SchedulingCardState.Learning, result.State);
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject { get; } = subject;
    }

    private sealed class FakeSchedulingStateRepository(SchedulingState state) : ISchedulingStateRepository
    {
        public string? UserId { get; private set; }

        public SchedulingState? UpdatedState { get; private set; }

        public Task<SchedulingState?> FindByItemAndUserAsync(
            Guid retrievalItemId,
            string userId,
            CancellationToken cancellationToken)
        {
            UserId = userId;
            return Task.FromResult<SchedulingState?>(retrievalItemId == state.CardId ? state : null);
        }

        public Task<SchedulingState?> UpdateByItemAndUserAsync(
            Guid retrievalItemId,
            string userId,
            SchedulingState updatedState,
            CancellationToken cancellationToken)
        {
            UserId = userId;
            UpdatedState = updatedState;
            return Task.FromResult<SchedulingState?>(retrievalItemId == updatedState.CardId ? updatedState : null);
        }
    }
}
