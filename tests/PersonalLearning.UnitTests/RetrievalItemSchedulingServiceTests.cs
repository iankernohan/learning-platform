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
        var initialState = new SchedulingState(
            itemId,
            SchedulingCardState.New,
            null,
            null,
            null,
            reviewedAt.AddDays(-1),
            null);
        var engine = new FsrsSchedulingEngine();
        var repository = new FakeSchedulingStateRepository(
            initialState);
        var service = new RetrievalItemSchedulingService(
            new FakeCurrentUser("owner"),
            engine,
            repository);

        var result = await service.ReviewAsync(itemId, SchedulingRating.Good, reviewedAt, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("owner", repository.UserId);
        Assert.Equal(result, repository.UpdatedState);
        Assert.Equal(reviewedAt, result.LastReview);
        Assert.Equal(SchedulingCardState.Learning, result.State);
        Assert.Equal(engine.Review(initialState, SchedulingRating.Good, reviewedAt), result);
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject { get; } = subject;
    }

    private sealed class FakeSchedulingStateRepository(SchedulingState state) : ISchedulingStateRepository
    {
        public string? UserId { get; private set; }

        public SchedulingState? UpdatedState { get; private set; }

        public Task<SchedulingState?> ReviewAndUpdateAsync(
            Guid retrievalItemId,
            string userId,
            Func<SchedulingState, SchedulingState> review,
            CancellationToken cancellationToken)
        {
            UserId = userId;
            if (retrievalItemId != state.CardId)
            {
                return Task.FromResult<SchedulingState?>(null);
            }

            var updatedState = review(state);
            UpdatedState = updatedState;
            return Task.FromResult<SchedulingState?>(updatedState);
        }
    }
}
