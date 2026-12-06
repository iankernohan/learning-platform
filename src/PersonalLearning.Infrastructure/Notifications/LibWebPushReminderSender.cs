using System.Net;
using System.Security.Cryptography;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Infrastructure.Notifications;

public sealed class LibWebPushReminderSender : IWebPushReminderSender
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    private readonly PushServiceClient _client;
    private readonly WebPushOptions _options;
    private readonly VapidAuthentication? _authentication;
    private readonly TimeSpan _timeout;

    public LibWebPushReminderSender(
        HttpClient httpClient,
        WebPushOptions options)
        : this(httpClient, options, DefaultTimeout)
    {
    }

    internal LibWebPushReminderSender(
        HttpClient httpClient,
        WebPushOptions options,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _timeout = timeout;
        _client = new PushServiceClient(httpClient);

        if (options.IsConfigured)
        {
            _authentication = new VapidAuthentication(
                options.PublicKey!.Trim(),
                options.PrivateKey!.Trim())
            {
                Subject = options.Subject!.Trim()
            };
        }
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task<WebPushDeliveryResult> SendAsync(
        PushSubscriptionRecord subscription,
        WebPushReminderPayload payload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(payload);

        if (!IsConfigured || _authentication is null)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Unavailable,
                ErrorMessage: "Web Push reminder delivery is not configured.");
        }

        string validatedEndpoint;
        try
        {
            validatedEndpoint = PushSubscriptionRecord.ValidateAndNormalizeEndpoint(subscription.Endpoint);
        }
        catch (ArgumentException ex)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Failed,
                ErrorMessage: ex.Message);
        }

        var pushSubscription = new PushSubscription
        {
            Endpoint = validatedEndpoint,
            Keys = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["p256dh"] = subscription.P256dh,
                ["auth"] = subscription.Auth
            }
        };

        var pushMessage = new PushMessage(payload.ToJson());

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        try
        {
            await _client.RequestPushMessageDeliveryAsync(
                pushSubscription,
                pushMessage,
                _authentication,
                timeoutCts.Token);

            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Sent,
                (int)HttpStatusCode.Created);
        }
        catch (PushServiceClientException ex) when (
            ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.SubscriptionGone,
                (int)ex.StatusCode,
                "Push subscription is no longer valid.");
        }
        catch (PushServiceClientException ex)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Failed,
                (int)ex.StatusCode,
                $"Push service returned HTTP {(int)ex.StatusCode}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Failed,
                ErrorMessage: "Push delivery request timed out.");
        }
        catch (HttpRequestException)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Failed,
                ErrorMessage: "Push delivery network request failed.");
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or CryptographicException)
        {
            return new WebPushDeliveryResult(
                WebPushDeliveryStatus.Failed,
                ErrorMessage: "Push delivery failed due to invalid subscription key or encryption parameters.");
        }
    }
}
