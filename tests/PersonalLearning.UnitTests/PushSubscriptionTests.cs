using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.UnitTests;

public sealed class PushSubscriptionTests
{
    private static readonly string ValidP256dh = Convert.ToBase64String(Enumerable.Range(1, 65).Select(i => (byte)i).ToArray())
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');

    private static readonly string ValidAuth = Convert.ToBase64String(Enumerable.Range(1, 16).Select(i => (byte)i).ToArray())
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');

    private static readonly DateTimeOffset FixedNow = new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("https://web.push.apple.com/QBS123456")]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc-123_XYZ")]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/token-value")]
    public void ValidPublicHttpsEndpointsAreAccepted(string endpoint)
    {
        var record = new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            endpoint,
            ValidP256dh,
            ValidAuth,
            "  iPhone\r\nSafari  ",
            FixedNow,
            FixedNow);

        Assert.Equal(endpoint, record.Endpoint);
        Assert.Equal("iPhoneSafari", record.DeviceLabel);
        Assert.Equal(new Uri(endpoint).Host, record.GetEndpointHost());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-uri")]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc")]
    [InlineData("ftp://fcm.googleapis.com/fcm/send/abc")]
    [InlineData("https://user:pass@fcm.googleapis.com/fcm/send/abc")]
    [InlineData("https://localhost/push")]
    [InlineData("https://sub.localhost/push")]
    [InlineData("https://printer.local/push")]
    [InlineData("https://metadata.google.internal/computeMetadata/v1")]
    [InlineData("https://redis/push")]
    [InlineData("https://127.0.0.1/push")]
    [InlineData("https://10.0.0.1/push")]
    [InlineData("https://172.16.0.1/push")]
    [InlineData("https://192.168.1.1/push")]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://100.64.0.1/push")]
    [InlineData("https://0.0.0.0/push")]
    [InlineData("https://224.0.0.1/push")]
    [InlineData("https://[::1]/push")]
    [InlineData("https://[fe80::1]/push")]
    [InlineData("https://[fc00::1]/push")]
    [InlineData("https://[fd12:3456::1]/push")]
    [InlineData("https://[::ffff:127.0.0.1]/push")]
    [InlineData("https://[::ffff:169.254.169.254]/push")]
    public void InvalidOrNonPublicEndpointsAreRejected(string endpoint)
    {
        Assert.Throws<ArgumentException>(() => new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            endpoint,
            ValidP256dh,
            ValidAuth,
            null,
            FixedNow,
            FixedNow));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not+base64url/with+standard")]
    [InlineData("invalid!chars@here")]
    [InlineData("a")]
    [InlineData("abc===invalid")]
    public void InvalidBase64UrlKeysAreRejected(string badKey)
    {
        Assert.Throws<ArgumentException>(() => new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            "https://fcm.googleapis.com/fcm/send/abc",
            badKey,
            ValidAuth,
            null,
            FixedNow,
            FixedNow));

        Assert.Throws<ArgumentException>(() => new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            "https://fcm.googleapis.com/fcm/send/abc",
            ValidP256dh,
            badKey,
            null,
            FixedNow,
            FixedNow));
    }

    [Fact]
    public void OverlongDeviceLabelIsRejected()
    {
        var tooLong = new string('a', PushSubscriptionRecord.MaxDeviceLabelLength + 1);

        Assert.Throws<ArgumentException>(() => new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            "https://fcm.googleapis.com/fcm/send/abc",
            ValidP256dh,
            ValidAuth,
            tooLong,
            FixedNow,
            FixedNow));
    }

    [Fact]
    public async Task UpsertIsIdempotentAndEnforcesPerUserCap()
    {
        var repository = new InMemoryPushSubscriptionRepository();
        var service = new PushSubscriptionService(
            new FakeCurrentUser("user-1"),
            repository,
            WebPushOptions.Disabled,
            new FixedTimeProvider(FixedNow));

        PushSubscriptionSummary? first = null;
        for (var i = 0; i < PushSubscriptionService.MaxSubscriptionsPerUser; i++)
        {
            var created = await service.UpsertAsync(
                $"https://web.push.apple.com/device-{i}",
                ValidP256dh,
                ValidAuth,
                $"Device {i}",
                CancellationToken.None);
            first ??= created;
        }

        // 11th distinct endpoint must be rejected.
        await Assert.ThrowsAsync<PushSubscriptionLimitExceededException>(() => service.UpsertAsync(
            "https://web.push.apple.com/device-overflow",
            ValidP256dh,
            ValidAuth,
            "Overflow Device",
            CancellationToken.None));

        // Updating an existing endpoint when at the cap must still succeed idempotently.
        var updated = await service.UpsertAsync(
            "https://web.push.apple.com/device-0",
            ValidP256dh,
            ValidAuth,
            "Updated Device 0",
            CancellationToken.None);

        Assert.Equal(first!.Id, updated.Id);
        Assert.Equal("Updated Device 0", updated.DeviceLabel);
        Assert.Equal("web.push.apple.com", updated.EndpointHost);
        Assert.Equal(PushSubscriptionService.MaxSubscriptionsPerUser, repository.Records.Count);
    }

    [Fact]
    public async Task DeleteRejectsEmptyGuidAndEnforcesOwnerScope()
    {
        var repository = new InMemoryPushSubscriptionRepository();
        var userAService = new PushSubscriptionService(
            new FakeCurrentUser("user-a"),
            repository,
            WebPushOptions.Disabled,
            new FixedTimeProvider(FixedNow));
        var userBService = new PushSubscriptionService(
            new FakeCurrentUser("user-b"),
            repository,
            WebPushOptions.Disabled,
            new FixedTimeProvider(FixedNow));

        var created = await userAService.UpsertAsync(
            "https://web.push.apple.com/user-a-device",
            ValidP256dh,
            ValidAuth,
            "iPhone",
            CancellationToken.None);

        Assert.False(await userAService.DeleteAsync(Guid.Empty, CancellationToken.None));
        Assert.False(await userBService.DeleteAsync(created.Id, CancellationToken.None));
        Assert.Single(repository.Records);

        Assert.True(await userAService.DeleteAsync(created.Id, CancellationToken.None));
        Assert.Empty(repository.Records);
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject { get; } = subject;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class InMemoryPushSubscriptionRepository : IPushSubscriptionRepository
    {
        public List<PushSubscriptionRecord> Records { get; } = [];

        public Task<IReadOnlyList<PushSubscriptionRecord>> ListByUserAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PushSubscriptionRecord>>(
                Records.Where(record => record.UserId == userId).ToArray());

        public Task<PushSubscriptionRecord?> FindByEndpointAsync(string userId, string endpoint, CancellationToken cancellationToken) =>
            Task.FromResult(Records.SingleOrDefault(record => record.UserId == userId && record.Endpoint == endpoint));

        public Task<int> CountByUserAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult(Records.Count(record => record.UserId == userId));

        public Task AddAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken)
        {
            Records.Add(subscription);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task MarkUsedAsync(string userId, Guid id, DateTimeOffset usedAt, CancellationToken cancellationToken)
        {
            var match = Records.SingleOrDefault(record => record.UserId == userId && record.Id == id);
            match?.MarkUsed(usedAt);
            return Task.CompletedTask;
        }

        public Task<bool> DeleteAsync(string userId, Guid id, CancellationToken cancellationToken)
        {
            var removed = Records.RemoveAll(record => record.UserId == userId && record.Id == id);
            return Task.FromResult(removed > 0);
        }
    }
}
