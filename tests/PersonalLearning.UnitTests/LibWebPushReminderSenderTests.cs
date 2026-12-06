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

    [Theory]
    [InlineData("http://web.push.apple.com/insecure")]
    [InlineData("https://localhost/push")]
    [InlineData("https://192.168.1.10/push")]
    public async Task RejectsDisallowedEndpointWithoutOutboundHttpRequest(string disallowedEndpoint)
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.Created);
        using var httpClient = new HttpClient(handler);
        var sender = new LibWebPushReminderSender(httpClient, CreateValidOptions());
        var subscription = CreateSubscription();
        typeof(PushSubscriptionRecord)
            .GetProperty(nameof(PushSubscriptionRecord.Endpoint))!
            .SetValue(subscription, disallowedEndpoint);

        var result = await sender.SendAsync(
            subscription,
            CreatePayload(),
            CancellationToken.None);

        Assert.Equal(WebPushDeliveryStatus.Failed, result.Status);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task ReturnsFailedWhenRequestTimesOut()
    {
        var handler = new TimeoutHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        var sender = new LibWebPushReminderSender(
            httpClient,
            CreateValidOptions(),
            TimeSpan.FromMilliseconds(20));

        var result = await sender.SendAsync(
            CreateSubscription(),
            CreatePayload(),
            CancellationToken.None);

        Assert.Equal(WebPushDeliveryStatus.Failed, result.Status);
        Assert.Contains("timed out", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReturnsFailedWhenHttpRequestExceptionOccurs()
    {
        var handler = new ThrowingHttpMessageHandler(new HttpRequestException("Network unreachable"));
        using var httpClient = new HttpClient(handler);
        var sender = new LibWebPushReminderSender(httpClient, CreateValidOptions());

        var result = await sender.SendAsync(
            CreateSubscription(),
            CreatePayload(),
            CancellationToken.None);

        Assert.Equal(WebPushDeliveryStatus.Failed, result.Status);
    }

    [Fact]
    public async Task ReturnsFailedWhenStoredSubscriptionKeyIsMalformed()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.Created);
        using var httpClient = new HttpClient(handler);
        var sender = new LibWebPushReminderSender(httpClient, CreateValidOptions());
        var subscription = new PushSubscriptionRecord(
            Guid.NewGuid(),
            "user-1",
            "https://web.push.apple.com/QHs1234567890",
            "AQID",
            "BAUG",
            "Malformed Key Device",
            FixedNow,
            FixedNow);

        var result = await sender.SendAsync(
            subscription,
            CreatePayload(),
            CancellationToken.None);

        Assert.Equal(WebPushDeliveryStatus.Failed, result.Status);
        Assert.Equal(0, handler.CallCount);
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
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(new HttpResponseMessage(statusCode));
        }
    }

    private sealed class TimeoutHttpMessageHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Created);
        }
    }

    private sealed class ThrowingHttpMessageHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }
}
