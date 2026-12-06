using System.Net;
using System.Security.Cryptography;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Domain.Notifications;
using PersonalLearning.Infrastructure.Notifications;

namespace PersonalLearning.UnitTests;

public sealed class LibWebPushReminderSenderTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 6, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ReturnsUnavailableWhenWebPushIsDisabled()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(HttpStatusCode.Created));
        var sender = new LibWebPushReminderSender(httpClient, WebPushOptions.Disabled);

        Assert.False(sender.IsConfigured);

        var result = await sender.SendAsync(
            CreateSubscription(),
            CreatePayload(),
            CancellationToken.None);

        Assert.Equal(WebPushDeliveryStatus.Unavailable, result.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, WebPushDeliveryStatus.Sent)]
    [InlineData(HttpStatusCode.NotFound, WebPushDeliveryStatus.SubscriptionGone)]
    [InlineData(HttpStatusCode.Gone, WebPushDeliveryStatus.SubscriptionGone)]
    [InlineData(HttpStatusCode.InternalServerError, WebPushDeliveryStatus.Failed)]
    public async Task MapsPushServiceHttpStatusCodesToStructuredResults(
        HttpStatusCode statusCode,
        WebPushDeliveryStatus expectedStatus)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(statusCode));
        var sender = new LibWebPushReminderSender(httpClient, CreateValidOptions());

        Assert.True(sender.IsConfigured);

        var result = await sender.SendAsync(
            CreateSubscription(),
            CreatePayload(),
            CancellationToken.None);

        Assert.Equal(expectedStatus, result.Status);
    }

    private static WebPushOptions CreateValidOptions()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdsa.ExportParameters(true);
        var publicKey = new byte[65];
        publicKey[0] = 0x04;
        Buffer.BlockCopy(parameters.Q.X!, 0, publicKey, 1, 32);
        Buffer.BlockCopy(parameters.Q.Y!, 0, publicKey, 33, 32);

        return new WebPushOptions(
            Enabled: true,
            Subject: "mailto:reminders@example.test",
            PublicKey: Base64UrlEncode(publicKey),
            PrivateKey: Base64UrlEncode(parameters.D!));
    }

    private static PushSubscriptionRecord CreateSubscription()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdsa.ExportParameters(false);
        var p256dh = new byte[65];
        p256dh[0] = 0x04;
        Buffer.BlockCopy(parameters.Q.X!, 0, p256dh, 1, 32);
        Buffer.BlockCopy(parameters.Q.Y!, 0, p256dh, 33, 32);

        var auth = RandomNumberGenerator.GetBytes(16);

        return new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            "https://web.push.apple.com/QHs1234567890",
            Base64UrlEncode(p256dh),
            Base64UrlEncode(auth),
            "iPhone Safari",
            FixedNow,
            FixedNow);
    }

    private static WebPushReminderPayload CreatePayload() =>
        WebPushReminderPayloadFormatter.Format(
            2,
            1,
            1,
            new Uri("https://app.example.test/?view=review"),
            DateOnly.FromDateTime(FixedNow.UtcDateTime));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private sealed class StubHttpMessageHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode));
    }
}
