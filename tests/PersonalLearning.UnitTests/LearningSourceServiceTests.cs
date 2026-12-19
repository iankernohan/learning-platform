using PersonalLearning.Application.Identity;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.UnitTests;

public sealed class LearningSourceServiceTests
{
    [Fact]
    public async Task DeleteAsyncScopesDeletionToCurrentUserAndReturnsTrueWhenDeleted()
    {
        var sourceId = Guid.NewGuid();
        var repository = new RecordingLearningSourceRepository(deleteResult: true);
        var service = new LearningSourceService(new StubCurrentUser("owner-user"), repository);

        var deleted = await service.DeleteAsync(sourceId, CancellationToken.None);

        Assert.True(deleted);
        Assert.Equal((sourceId, "owner-user"), repository.LastDeleted);
    }

    [Fact]
    public async Task DeleteAsyncReturnsFalseWhenSourceDoesNotExistOrBelongsToAnotherUser()
    {
        var sourceId = Guid.NewGuid();
        var repository = new RecordingLearningSourceRepository(deleteResult: false);
        var service = new LearningSourceService(new StubCurrentUser("other-user"), repository);

        var deleted = await service.DeleteAsync(sourceId, CancellationToken.None);

        Assert.False(deleted);
        Assert.Equal((sourceId, "other-user"), repository.LastDeleted);
    }

    [Fact]
    public void ReconcileRemainingItemsReindexesOrderUpdatesCurrentItemIndexAndKeepsActiveSessionOpen()
    {
        var session = new ReviewSession("user-1", DateTimeOffset.UtcNow);
        var item0 = new ReviewSessionItem(session.Id, "user-1", Guid.NewGuid(), 0, "Q0?", RetrievalExerciseType.Recall, false);
        var item1 = new ReviewSessionItem(session.Id, "user-1", Guid.NewGuid(), 1, "Q1?", RetrievalExerciseType.Recall, false);
        var item2 = new ReviewSessionItem(session.Id, "user-1", Guid.NewGuid(), 2, "Q2?", RetrievalExerciseType.Recall, false);
        session.AddItem(item0);
        session.AddItem(item1);
        session.AddItem(item2);

        item0.SetEvaluation("A0", null, "{}");
        session.CompleteCurrentItem(item0, DateTimeOffset.UtcNow);
        session.Items.Remove(item0);
        session.Items.Remove(item2);

        session.ReconcileRemainingItems(DateTimeOffset.UtcNow);

        Assert.Equal(0, item1.Order);
        Assert.Equal(0, session.CurrentItemIndex);
        Assert.Null(session.CompletedAt);
    }

    [Fact]
    public void ReconcileRemainingItemsCompletesSessionWhenAllRemainingItemsWereAlreadyCompleted()
    {
        var now = DateTimeOffset.UtcNow;
        var session = new ReviewSession("user-1", now);
        var item0 = new ReviewSessionItem(session.Id, "user-1", Guid.NewGuid(), 0, "Q0?", RetrievalExerciseType.Recall, false);
        var item1 = new ReviewSessionItem(session.Id, "user-1", Guid.NewGuid(), 1, "Q1?", RetrievalExerciseType.Recall, false);
        session.AddItem(item0);
        session.AddItem(item1);

        item0.SetEvaluation("A0", null, "{}");
        session.CompleteCurrentItem(item0, now);
        session.Items.Remove(item1);

        session.ReconcileRemainingItems(now.AddMinutes(1));

        Assert.Equal(0, item0.Order);
        Assert.Equal(1, session.CurrentItemIndex);
        Assert.NotNull(session.CompletedAt);
    }

    [Fact]
    public async Task ListSummariesAsyncScopesToCurrentUserAndForwardsFilter()
    {
        var repository = new RecordingLearningSourceRepository(deleteResult: true);
        var service = new LearningSourceService(new StubCurrentUser("owner-user"), repository);
        var filter = new LearningSourceListFilter("optics", LearningSourceStatusFilter.NeedsReview);

        var page = await service.ListSummariesAsync(20, 10, filter, CancellationToken.None);

        Assert.Equal(("owner-user", 20, 10, filter), repository.LastListSummaries);
        Assert.Equal(20, page.Offset);
        Assert.Equal(10, page.Limit);
    }

    private sealed class StubCurrentUser(string subject) : ICurrentUser
    {
        public string Subject => subject;
    }

    private sealed class RecordingLearningSourceRepository(bool deleteResult) : ILearningSourceRepository
    {
        public (Guid SourceId, string UserId)? LastDeleted { get; private set; }

        public (string UserId, int Offset, int Limit, LearningSourceListFilter? Filter)? LastListSummaries { get; private set; }

        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<LearningSource?> TryStartProcessingAsync(Guid sourceId, string userId, Guid attemptId, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task FailProcessingAsync(Guid sourceId, string userId, Guid attemptId, string errorCode, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<LearningSourcePage> ListByUserAsync(string userId, int offset, int limit, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<LearningSourceSummaryPage> ListSummariesByUserAsync(
            string userId,
            int offset,
            int limit,
            LearningSourceListFilter? filter,
            CancellationToken cancellationToken)
        {
            LastListSummaries = (userId, offset, limit, filter);
            return Task.FromResult(new LearningSourceSummaryPage([], offset, limit, 0));
        }

        public Task<bool> DeleteByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken)
        {
            LastDeleted = (sourceId, userId);
            return Task.FromResult(deleteResult);
        }
    }
}
