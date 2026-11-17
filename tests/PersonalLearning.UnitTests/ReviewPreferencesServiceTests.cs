using PersonalLearning.Application.Identity;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewPreferencesServiceTests
{
    [Fact]
    public async Task ReturnsDefaultsWithoutPersistingARecord()
    {
        var repository = new FakeRepository();
        var service = new ReviewPreferencesService(new FakeCurrentUser("owner"), repository);

        var preferences = await service.GetAsync(CancellationToken.None);

        Assert.Equal("owner", preferences.UserId);
        Assert.Equal(10, preferences.TargetDurationMinutes);
        Assert.Equal(20, preferences.MaximumDueItemsPerSession);
        Assert.Equal(5, preferences.MaximumNewItemsPerUtcDay);
        Assert.Equal(0.9, preferences.DesiredRetention);
        Assert.Null(repository.Saved);
    }

    [Fact]
    public async Task ConfiguredRetentionOverridesOnlyTheUnsavedDefault()
    {
        var repository = new FakeRepository();
        var service = new ReviewPreferencesService(
            new FakeCurrentUser("owner"),
            repository,
            defaultDesiredRetention: 0.82);

        var preferences = await service.GetAsync(CancellationToken.None);

        Assert.Equal(0.82, preferences.DesiredRetention);
        Assert.Null(repository.Saved);
    }

    [Fact]
    public async Task ValidUpdatePersistsAllValuesForTheCurrentUser()
    {
        var repository = new FakeRepository();
        var service = new ReviewPreferencesService(new FakeCurrentUser("owner"), repository);

        var preferences = await service.UpdateAsync(30, 12, 0, 0.8, CancellationToken.None);

        Assert.Equal("owner", preferences.UserId);
        Assert.Same(preferences, repository.Saved);
    }

    [Theory]
    [InlineData(0, 20, 5, 0.9)]
    [InlineData(121, 20, 5, 0.9)]
    [InlineData(10, 0, 5, 0.9)]
    [InlineData(10, 101, 5, 0.9)]
    [InlineData(10, 20, -1, 0.9)]
    [InlineData(10, 20, 51, 0.9)]
    [InlineData(10, 20, 5, 0.69)]
    [InlineData(10, 20, 5, 1.0)]
    [InlineData(10, 20, 5, double.NaN)]
    public async Task InvalidUpdateIsRejectedWithoutPersistence(
        int targetDurationMinutes,
        int maximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay,
        double desiredRetention)
    {
        var repository = new FakeRepository();
        var service = new ReviewPreferencesService(new FakeCurrentUser("owner"), repository);

        await Assert.ThrowsAsync<InvalidReviewPreferencesException>(() => service.UpdateAsync(
            targetDurationMinutes,
            maximumDueItemsPerSession,
            maximumNewItemsPerUtcDay,
            desiredRetention,
            CancellationToken.None));

        Assert.Null(repository.Saved);
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject { get; } = subject;
    }

    private sealed class FakeRepository : IReviewPreferencesRepository
    {
        public ReviewPreferencesRecord? Saved { get; private set; }

        public Task<ReviewPreferencesRecord?> GetAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(Saved?.UserId == userId ? Saved : null);

        public Task UpsertAsync(ReviewPreferencesRecord preferences, CancellationToken cancellationToken)
        {
            Saved = preferences;
            return Task.CompletedTask;
        }
    }
}
