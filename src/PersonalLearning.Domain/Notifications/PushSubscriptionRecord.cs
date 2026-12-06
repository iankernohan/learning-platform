using System.Net;
using System.Net.Sockets;

namespace PersonalLearning.Domain.Notifications;

public sealed class PushSubscriptionRecord
{
    public const int MaxEndpointLength = 2048;
    public const int MaxP256dhLength = 256;
    public const int MaxAuthLength = 128;
    public const int MaxDeviceLabelLength = 100;

    private PushSubscriptionRecord()
    {
        UserId = string.Empty;
        Endpoint = string.Empty;
        P256dh = string.Empty;
        Auth = string.Empty;
    }

    public PushSubscriptionRecord(
        Guid id,
        string userId,
        string endpoint,
        string p256dh,
        string auth,
        string? deviceLabel,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? lastUsedAt = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Push subscription ID cannot be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        Id = id;
        UserId = userId.Trim();
        Endpoint = ValidateAndNormalizeEndpoint(endpoint);
        P256dh = ValidateAndNormalizeBase64UrlKey(p256dh, nameof(p256dh), MaxP256dhLength);
        Auth = ValidateAndNormalizeBase64UrlKey(auth, nameof(auth), MaxAuthLength);
        DeviceLabel = NormalizeAndValidateDeviceLabel(deviceLabel);
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        LastUsedAt = lastUsedAt;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public string Endpoint { get; private set; }

    public string P256dh { get; private set; }

    public string Auth { get; private set; }

    public string? DeviceLabel { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    public void UpdateKeys(string p256dh, string auth, string? deviceLabel, DateTimeOffset updatedAt)
    {
        P256dh = ValidateAndNormalizeBase64UrlKey(p256dh, nameof(p256dh), MaxP256dhLength);
        Auth = ValidateAndNormalizeBase64UrlKey(auth, nameof(auth), MaxAuthLength);
        DeviceLabel = NormalizeAndValidateDeviceLabel(deviceLabel);
        UpdatedAt = updatedAt;
    }

    public void MarkUsed(DateTimeOffset usedAt)
    {
        LastUsedAt = usedAt;
    }

    public string GetEndpointHost() => new Uri(Endpoint, UriKind.Absolute).Host;

    public static string ValidateAndNormalizeEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new ArgumentException("Push subscription endpoint is required.", nameof(endpoint));
        }

        var trimmed = endpoint.Trim();
        if (trimmed.Length > MaxEndpointLength)
        {
            throw new ArgumentException(
                $"Push subscription endpoint must not exceed {MaxEndpointLength} characters.",
                nameof(endpoint));
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Push subscription endpoint must be a valid HTTPS URL.",
                nameof(endpoint));
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new ArgumentException(
                "Push subscription endpoint must not contain credentials and must specify a host.",
                nameof(endpoint));
        }

        if (IsDisallowedHost(uri))
        {
            throw new ArgumentException(
                "Push subscription endpoint host must be a public internet host.",
                nameof(endpoint));
        }

        return trimmed;
    }

    public static string ValidateAndNormalizeBase64UrlKey(string? value, string paramName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"Push subscription key '{paramName}' is required.", paramName);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException(
                $"Push subscription key '{paramName}' must not exceed {maxLength} characters.",
                paramName);
        }

        if (!TryDecodeBase64Url(trimmed, out var bytes) || bytes.Length == 0)
        {
            throw new ArgumentException(
                $"Push subscription key '{paramName}' must be a valid non-empty base64url string.",
                paramName);
        }

        return trimmed;
    }

    public static string? NormalizeAndValidateDeviceLabel(string? deviceLabel)
    {
        if (string.IsNullOrWhiteSpace(deviceLabel))
        {
            return null;
        }

        var sanitized = new string(deviceLabel
            .Trim()
            .Where(ch => !char.IsControl(ch))
            .ToArray())
            .Trim();

        if (sanitized.Length == 0)
        {
            return null;
        }

        if (sanitized.Length > MaxDeviceLabelLength)
        {
            throw new ArgumentException(
                $"Device label must not exceed {MaxDeviceLabelLength} characters.",
                nameof(deviceLabel));
        }

        return sanitized;
    }

    public static bool TryDecodeBase64Url(string value, out byte[] decoded)
    {
        decoded = [];
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var paddingStart = value.IndexOf('=');
        if (paddingStart >= 0)
        {
            var paddingLength = value.Length - paddingStart;
            if (paddingLength > 2)
            {
                return false;
            }

            for (var i = paddingStart; i < value.Length; i++)
            {
                if (value[i] != '=')
                {
                    return false;
                }
            }
        }

        var unpaddedLength = paddingStart >= 0 ? paddingStart : value.Length;
        if (unpaddedLength == 0 || unpaddedLength % 4 == 1)
        {
            return false;
        }

        for (var i = 0; i < unpaddedLength; i++)
        {
            var c = value[i];
            var isValid = (c >= 'A' && c <= 'Z') ||
                          (c >= 'a' && c <= 'z') ||
                          (c >= '0' && c <= '9') ||
                          c == '-' ||
                          c == '_';
            if (!isValid)
            {
                return false;
            }
        }

        var base64 = value[..unpaddedLength].Replace('-', '+').Replace('_', '/');
        var remainder = base64.Length % 4;
        if (remainder == 2)
        {
            base64 += "==";
        }
        else if (remainder == 3)
        {
            base64 += "=";
        }

        try
        {
            decoded = Convert.FromBase64String(base64);
            return decoded.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool IsDisallowedHost(Uri uri)
    {
        var host = uri.DnsSafeHost.TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(host))
        {
            return true;
        }

        if (host is "localhost" or "ip6-localhost" or "ip6-loopback" ||
            host.EndsWith(".localhost", StringComparison.Ordinal) ||
            host.EndsWith(".local", StringComparison.Ordinal) ||
            host.EndsWith(".internal", StringComparison.Ordinal))
        {
            return true;
        }

        if (IPAddress.TryParse(host, out var ipAddress))
        {
            return IsDisallowedIpAddress(ipAddress);
        }

        // Reject single-label hostnames (e.g., internal container or metadata hostnames without a dot).
        return !host.Contains('.', StringComparison.Ordinal);
    }

    private static bool IsDisallowedIpAddress(IPAddress ipAddress)
    {
        if (ipAddress.IsIPv4MappedToIPv6)
        {
            ipAddress = ipAddress.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ipAddress) ||
            ipAddress.Equals(IPAddress.Any) ||
            ipAddress.Equals(IPAddress.IPv6Any) ||
            ipAddress.Equals(IPAddress.Broadcast))
        {
            return true;
        }

        var bytes = ipAddress.GetAddressBytes();
        if (ipAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 0 || // 0.0.0.0/8 ("this network")
                   bytes[0] == 10 || // 10.0.0.0/8 (RFC 1918 private)
                   (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) || // 100.64.0.0/10 (CGNAT)
                   bytes[0] == 127 || // 127.0.0.0/8 (loopback)
                   (bytes[0] == 169 && bytes[1] == 254) || // 169.254.0.0/16 (link-local / cloud metadata)
                   (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) || // 172.16.0.0/12 (RFC 1918 private)
                   (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 0) || // 192.0.0.0/24 (IETF protocol)
                   (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 2) || // 192.0.2.0/24 (TEST-NET-1)
                   (bytes[0] == 192 && bytes[1] == 168) || // 192.168.0.0/16 (RFC 1918 private)
                   (bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19)) || // 198.18.0.0/15 (benchmark)
                   (bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100) || // 198.51.100.0/24 (TEST-NET-2)
                   (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113) || // 203.0.113.0/24 (TEST-NET-3)
                   bytes[0] >= 224; // 224.0.0.0/4 multicast + 240.0.0.0/4 reserved
        }

        if (ipAddress.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ipAddress.IsIPv6LinkLocal ||
                   ipAddress.IsIPv6SiteLocal ||
                   ipAddress.IsIPv6Multicast ||
                   (bytes[0] & 0xFE) == 0xFC || // fc00::/7 (unique local)
                   (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8); // 2001:db8::/32 (documentation)
        }

        return true;
    }
}
