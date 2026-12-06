using System.Net.Mail;
using PersonalLearning.Domain.Notifications;

namespace PersonalLearning.Application.Notifications;

public sealed record WebPushOptions(
    bool Enabled,
    string? Subject,
    string? PublicKey,
    string? PrivateKey)
{
    public const int ExpectedVapidPublicKeyBytes = 65;
    public const int ExpectedVapidPrivateKeyBytes = 32;

    public static WebPushOptions Disabled { get; } = new(false, null, null, null);

    public bool IsConfigured => Enabled && TryValidate(out _);

    public PushSubscriptionClientConfig ToClientConfig() =>
        IsConfigured
            ? new PushSubscriptionClientConfig(true, PublicKey!.Trim())
            : new PushSubscriptionClientConfig(false, null);

    public void Validate()
    {
        if (!TryValidate(out var error))
        {
            throw new InvalidOperationException(error);
        }
    }

    public bool TryValidate(out string? error)
    {
        if (!Enabled)
        {
            error = null;
            return true;
        }

        if (!IsValidVapidSubject(Subject))
        {
            error = "WebPush:Subject must be a valid 'mailto:' or 'https://' URI when WebPush:Enabled is true.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(PublicKey) ||
            !PushSubscriptionRecord.TryDecodeBase64Url(PublicKey.Trim(), out var publicKeyBytes) ||
            publicKeyBytes.Length != ExpectedVapidPublicKeyBytes)
        {
            error = "WebPush:PublicKey must be a valid base64url-encoded 65-byte VAPID P-256 public key when WebPush:Enabled is true.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(PrivateKey) ||
            !PushSubscriptionRecord.TryDecodeBase64Url(PrivateKey.Trim(), out var privateKeyBytes) ||
            privateKeyBytes.Length != ExpectedVapidPrivateKeyBytes)
        {
            error = "WebPush:PrivateKey must be a valid base64url-encoded 32-byte VAPID P-256 private key when WebPush:Enabled is true.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool IsValidVapidSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return false;
        }

        var trimmed = subject.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeMailto, StringComparison.OrdinalIgnoreCase))
        {
            var address = trimmed["mailto:".Length..];
            return !string.IsNullOrWhiteSpace(address) &&
                   !address.Any(char.IsWhiteSpace) &&
                   MailAddress.TryCreate(address, out var parsed) &&
                   string.Equals(parsed.Address, address, StringComparison.OrdinalIgnoreCase) &&
                   address.Contains('.', StringComparison.Ordinal);
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return string.IsNullOrEmpty(uri.UserInfo) && !string.IsNullOrWhiteSpace(uri.Host);
        }

        return false;
    }
}

public sealed record PushSubscriptionClientConfig(
    bool Enabled,
    string? VapidPublicKey);
