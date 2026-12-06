using PersonalLearning.Application.Notifications;

namespace PersonalLearning.UnitTests;

public sealed class WebPushOptionsTests
{
    private static readonly string ValidPublicKey = ToBase64Url(Enumerable.Range(1, 65).Select(i => (byte)i).ToArray());
    private static readonly string ValidPrivateKey = ToBase64Url(Enumerable.Range(100, 32).Select(i => (byte)i).ToArray());

    [Fact]
    public void DisabledConfigurationPassesValidationAndFailsClosedForClients()
    {
        var options = new WebPushOptions(false, null, null, null);

        options.Validate();
        Assert.False(options.IsConfigured);

        var clientConfig = options.ToClientConfig();
        Assert.False(clientConfig.Enabled);
        Assert.Null(clientConfig.VapidPublicKey);
    }

    [Theory]
    [InlineData("mailto:alerts@example.com")]
    [InlineData("https://app.example.com")]
    public void ValidEnabledConfigurationPassesValidationAndExposesOnlyPublicKey(string subject)
    {
        var options = new WebPushOptions(true, subject, ValidPublicKey, ValidPrivateKey);

        options.Validate();
        Assert.True(options.IsConfigured);

        var clientConfig = options.ToClientConfig();
        Assert.True(clientConfig.Enabled);
        Assert.Equal(ValidPublicKey, clientConfig.VapidPublicKey);
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData("", true, true)]
    [InlineData("http://app.example.com", true, true)]
    [InlineData("mailto:not-an-email", true, true)]
    [InlineData("mailto:alerts@example.com", false, true)]
    [InlineData("mailto:alerts@example.com", true, false)]
    public void IncompleteOrInvalidEnabledConfigurationFailsClosed(
        string? subject,
        bool useValidPublicKey,
        bool useValidPrivateKey)
    {
        var publicKey = useValidPublicKey ? ValidPublicKey : "short-key";
        var privateKey = useValidPrivateKey ? ValidPrivateKey : "short-secret-key";
        var options = new WebPushOptions(true, subject, publicKey, privateKey);

        Assert.False(options.IsConfigured);
        var clientConfig = options.ToClientConfig();
        Assert.False(clientConfig.Enabled);
        Assert.Null(clientConfig.VapidPublicKey);

        var exception = Assert.Throws<InvalidOperationException>(() => options.Validate());
        Assert.DoesNotContain(ValidPrivateKey, exception.Message);
        Assert.DoesNotContain("short-secret-key", exception.Message);
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
