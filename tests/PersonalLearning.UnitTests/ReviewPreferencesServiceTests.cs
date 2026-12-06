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
        Assert.False(preferences.EmailRemindersEnabled);
        Assert.Null(preferences.ReminderEmail);
        Assert.Equal("UTC", preferences.ReminderTimeZone);
        Assert.Equal(9, preferences.ReminderHourLocal);
        Assert.False(preferences.PushRemindersEnabled);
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

    [Fact]
    public async Task ValidReminderUpdatePersistsNormalizedValues()
    {
        var repository = new FakeRepository();
        var service = new ReviewPreferencesService(new FakeCurrentUser("owner"), repository);

        var preferences = await service.UpdateAsync(
            20,
            15,
            4,
            0.9,
            emailRemindersEnabled: true,
            reminderEmail: "  learner@example.com ",
            reminderTimeZone: " UTC ",
            reminderHourLocal: 7,
            CancellationToken.None,
            pushRemindersEnabled: true);

        Assert.True(preferences.EmailRemindersEnabled);
        Assert.Equal("learner@example.com", preferences.ReminderEmail);
        Assert.Equal("UTC", preferences.ReminderTimeZone);
        Assert.Equal(7, preferences.ReminderHourLocal);
        Assert.True(preferences.PushRemindersEnabled);
        Assert.Same(preferences, repository.Saved);
    }

    [Theory]
    [InlineData(true, null, "UTC", 9)]
    [InlineData(true, "   ", "UTC", 9)]
    [InlineData(true, "not-an-email", "UTC", 9)]
    [InlineData(true, "learner@localhost", "UTC", 9)]
    [InlineData(false, "invalid email", "UTC", 9)]
    [InlineData(false, null, "Invalid/Timezone_Does_Not_Exist", 9)]
    [InlineData(false, null, "UTC", -1)]
    [InlineData(false, null, "UTC", 24)]
    public async Task InvalidReminderPreferencesAreRejectedWithoutPersistence(
        bool emailRemindersEnabled,
        string? reminderEmail,
        string reminderTimeZone,
        int reminderHourLocal)
    {
        var repository = new FakeRepository();
        var service = new ReviewPreferencesService(new FakeCurrentUser("owner"), repository);

        await Assert.ThrowsAsync<InvalidReviewPreferencesException>(() => service.UpdateAsync(
            10,
            20,
            5,
            0.9,
            emailRemindersEnabled,
            reminderEmail,
            reminderTimeZone,
            reminderHourLocal,
            CancellationToken.None));

        Assert.Null(repository.Saved);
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

        public Task<IReadOnlyList<ReviewPreferencesRecord>> GetOptedInPreferencesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReviewPreferencesRecord>>(
                Saved is { EmailRemindersEnabled: true, ReminderEmail: not null } ? [Saved] : []);
    }
}
