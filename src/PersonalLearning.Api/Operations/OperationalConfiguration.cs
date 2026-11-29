using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace PersonalLearning.Api.Operations;

internal sealed record ForwardedHeadersSettings(
    int ForwardLimit,
    bool TrustAnyProxy,
    IReadOnlyList<IPAddress> KnownProxies,
    IReadOnlyList<System.Net.IPNetwork> KnownNetworks);

internal sealed record HealthCheckSettings(TimeSpan ReadinessTimeout);

internal sealed record OpenApiSettings(bool Enabled);

internal sealed record CorsSettings(IReadOnlyList<string> AllowedOrigins);

internal sealed record WorkflowStartupSummary(
    string Workflow,
    bool Enabled,
    string Provider,
    string Model);

internal static class OperationalConfiguration
{
    public const string CorsPolicyName = "ConfiguredOrigins";

    public const int DefaultForwardLimit = 1;
    public const int MinimumForwardLimit = 1;
    public const int MaximumForwardLimit = 10;

    public const int DefaultReadinessTimeoutSeconds = 3;
    public const int MinimumReadinessTimeoutSeconds = 1;
    public const int MaximumReadinessTimeoutSeconds = 30;

    public static OpenApiSettings ParseOpenApiSettings(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var enabled = ParseBoolean(
            configuration["OpenApi:Enabled"],
            defaultValue: environment.IsDevelopment(),
            "OpenApi:Enabled");

        return new OpenApiSettings(enabled);
    }

    public static CorsSettings ParseCorsSettings(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var section = configuration.GetSection("Cors:AllowedOrigins");
        var children = section.GetChildren().ToArray();

        if (children.Length > 0 && !string.IsNullOrEmpty(section.Value))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins cannot combine a scalar value with indexed items.");
        }

        var rawEntries = new List<string>();
        if (children.Length > 0)
        {
            foreach (var child in children)
            {
                if (child.GetChildren().Any())
                {
                    throw new InvalidOperationException(
                        "Cors:AllowedOrigins entries must be string origins.");
                }

                if (string.IsNullOrWhiteSpace(child.Value))
                {
                    throw new InvalidOperationException(
                        "Cors:AllowedOrigins must not contain empty entries.");
                }

                rawEntries.Add(child.Value);
            }
        }
        else if (section.Value is not null)
        {
            if (section.Value.Length == 0)
            {
                return new CorsSettings([]);
            }

            if (string.IsNullOrWhiteSpace(section.Value))
            {
                throw new InvalidOperationException(
                    "Cors:AllowedOrigins must not contain empty entries.");
            }

            var parts = section.Value.Split([';', ','], StringSplitOptions.None);
            foreach (var part in parts)
            {
                if (string.IsNullOrWhiteSpace(part))
                {
                    throw new InvalidOperationException(
                        "Cors:AllowedOrigins must not contain empty entries.");
                }

                rawEntries.Add(part);
            }
        }

        var origins = new List<string>(rawEntries.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawEntry in rawEntries)
        {
            var normalizedOrigin = ValidateAndNormalizeCorsOrigin(rawEntry, environment);
            if (seen.Add(normalizedOrigin))
            {
                origins.Add(normalizedOrigin);
            }
        }

        return new CorsSettings(origins);
    }

    public static ForwardedHeadersSettings ParseForwardedHeadersSettings(IConfiguration configuration)
    {
        var section = configuration.GetSection("ForwardedHeaders");

        var forwardLimit = ParseBoundedInt(
            section["ForwardLimit"],
            DefaultForwardLimit,
            MinimumForwardLimit,
            MaximumForwardLimit,
            "ForwardedHeaders:ForwardLimit");

        var trustAnyProxy = ParseBoolean(
            section["TrustAnyProxy"],
            defaultValue: false,
            "ForwardedHeaders:TrustAnyProxy");

        var knownProxiesSection = section.GetSection("KnownProxies");
        if (!string.IsNullOrWhiteSpace(knownProxiesSection.Value))
        {
            throw new InvalidOperationException(
                "ForwardedHeaders:KnownProxies must be configured as an indexed list (for example, ForwardedHeaders:KnownProxies:0).");
        }

        var knownProxies = new List<IPAddress>();
        foreach (var child in knownProxiesSection.GetChildren())
        {
            if (string.IsNullOrWhiteSpace(child.Value))
            {
                continue;
            }

            if (!IPAddress.TryParse(child.Value.Trim(), out var ipAddress))
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownProxies contains an invalid IP address.");
            }

            knownProxies.Add(ipAddress);
        }

        var knownNetworksSection = section.GetSection("KnownNetworks");
        if (!string.IsNullOrWhiteSpace(knownNetworksSection.Value))
        {
            throw new InvalidOperationException(
                "ForwardedHeaders:KnownNetworks must be configured as an indexed list (for example, ForwardedHeaders:KnownNetworks:0).");
        }

        var knownNetworks = new List<System.Net.IPNetwork>();
        foreach (var child in knownNetworksSection.GetChildren())
        {
            if (string.IsNullOrWhiteSpace(child.Value))
            {
                continue;
            }

            if (!System.Net.IPNetwork.TryParse(child.Value.Trim(), out var network))
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownNetworks contains an invalid CIDR network.");
            }

            knownNetworks.Add(network);
        }

        return new ForwardedHeadersSettings(
            forwardLimit,
            trustAnyProxy,
            knownProxies,
            knownNetworks);
    }

    public static void ApplyForwardedHeadersOptions(
        ForwardedHeadersOptions options,
        ForwardedHeadersSettings settings)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = settings.ForwardLimit;

        if (settings.TrustAnyProxy)
        {
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            return;
        }

        foreach (var proxy in settings.KnownProxies)
        {
            options.KnownProxies.Add(proxy);
        }

        foreach (var network in settings.KnownNetworks)
        {
            options.KnownIPNetworks.Add(network);
        }
    }

    public static HealthCheckSettings ParseHealthCheckSettings(IConfiguration configuration)
    {
        var timeoutSeconds = ParseBoundedInt(
            configuration["HealthChecks:ReadinessTimeoutSeconds"],
            DefaultReadinessTimeoutSeconds,
            MinimumReadinessTimeoutSeconds,
            MaximumReadinessTimeoutSeconds,
            "HealthChecks:ReadinessTimeoutSeconds");

        return new HealthCheckSettings(TimeSpan.FromSeconds(timeoutSeconds));
    }

    private static string ValidateAndNormalizeCorsOrigin(string rawEntry, IHostEnvironment environment)
    {
        var entry = rawEntry.Trim();
        if (entry.Length == 0)
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins must not contain empty entries.");
        }

        if (entry.Contains('*', StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins must not contain wildcard '*' origins.");
        }

        if (entry.Contains('?', StringComparison.Ordinal) ||
            entry.Contains('#', StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins entries must be origins without queries or fragments.");
        }

        if (!Uri.TryCreate(entry, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins contains a malformed origin URI.");
        }

        var isHttp = uri.Scheme == Uri.UriSchemeHttp;
        var isHttps = uri.Scheme == Uri.UriSchemeHttps;
        if (!isHttp && !isHttps)
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins entries must use http or https.");
        }

        if (environment.IsProduction() && !isHttps)
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins entries must use https in Production.");
        }

        if (string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins entries must be valid origins without userinfo.");
        }

        if (uri.AbsolutePath != "/" || entry.EndsWith('/'))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins entries must not contain a path or trailing slash.");
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static int ParseBoundedInt(
        string? rawValue,
        int defaultValue,
        int minimum,
        int maximum,
        string settingName)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return defaultValue;
        }

        if (!int.TryParse(rawValue, out var parsed) || parsed < minimum || parsed > maximum)
        {
            throw new InvalidOperationException(
                $"{settingName} must be an integer between {minimum} and {maximum}.");
        }

        return parsed;
    }

    private static bool ParseBoolean(string? rawValue, bool defaultValue, string settingName)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return defaultValue;
        }

        if (!bool.TryParse(rawValue, out var parsed))
        {
            throw new InvalidOperationException(
                $"{settingName} must be 'true' or 'false'.");
        }

        return parsed;
    }
}
