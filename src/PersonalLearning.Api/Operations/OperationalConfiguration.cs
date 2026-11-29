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

internal sealed record WorkflowStartupSummary(
    string Workflow,
    bool Enabled,
    string Provider,
    string Model);

internal static class OperationalConfiguration
{
    public const int DefaultForwardLimit = 1;
    public const int MinimumForwardLimit = 1;
    public const int MaximumForwardLimit = 10;

    public const int DefaultReadinessTimeoutSeconds = 3;
    public const int MinimumReadinessTimeoutSeconds = 1;
    public const int MaximumReadinessTimeoutSeconds = 30;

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
