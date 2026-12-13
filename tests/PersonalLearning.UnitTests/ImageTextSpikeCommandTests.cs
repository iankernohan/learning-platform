using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class ImageTextSpikeCommandTests : IDisposable
{
    private static readonly byte[] MinimalPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x11, 0x22, 0x33];
    private readonly string _tempDir;

    public ImageTextSpikeCommandTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"image-text-spike-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task FakeModeSweepsEffortAndDetailMatrixDeterministicallyWithoutNetworkOrApiKey()
    {
        await File.WriteAllBytesAsync(Path.Combine(_tempDir, "01-handwritten.png"), MinimalPng);
        await File.WriteAllTextAsync(
            Path.Combine(_tempDir, "01-handwritten.md"),
            "# Secret Note Title\n\n- Main idea\n  - Nested [illegible]\n1. Step one");
        await File.WriteAllBytesAsync(Path.Combine(_tempDir, "02-slide.png"), MinimalPng);

        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "image-text-spike",
                "--input-dir", _tempDir,
                "--provider", "fake"
            ],
            output,
            error,
            _ => null);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error.ToString());

        var lines = output.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var caseLines = lines.Where(l => l.StartsWith("image_text_case ", StringComparison.Ordinal)).ToArray();
        var cellLines = lines.Where(l => l.StartsWith("image_text_cell_summary ", StringComparison.Ordinal)).ToArray();
        var summaryLines = lines.Where(l => l.StartsWith("image_text_spike_summary ", StringComparison.Ordinal)).ToArray();

        // 2 efforts (none, low) * 3 details (low, high, auto) * 2 images = 12 case calls.
        Assert.Equal(12, caseLines.Length);
        Assert.Equal(6, cellLines.Length);
        Assert.Single(summaryLines);

        Assert.Contains(caseLines, l =>
            l.Contains("file=01-handwritten.png", StringComparison.Ordinal) &&
            l.Contains("effort=none", StringComparison.Ordinal) &&
            l.Contains("detail=low", StringComparison.Ordinal) &&
            l.Contains("input_tokens=180", StringComparison.Ordinal) &&
            l.Contains("output_tokens=65", StringComparison.Ordinal) &&
            l.Contains("has_illegible_text=true", StringComparison.Ordinal) &&
            l.Contains("warnings=1", StringComparison.Ordinal) &&
            l.Contains("heading_levels_match=true", StringComparison.Ordinal) &&
            l.Contains("list_structure_match=true", StringComparison.Ordinal) &&
            l.Contains("token_overlap_f1=1.000", StringComparison.Ordinal));

        Assert.Contains(caseLines, l =>
            l.Contains("file=02-slide.png", StringComparison.Ordinal) &&
            l.Contains("effort=low", StringComparison.Ordinal) &&
            l.Contains("detail=high", StringComparison.Ordinal) &&
            l.Contains("input_tokens=720", StringComparison.Ordinal) &&
            l.Contains("output_tokens=95", StringComparison.Ordinal) &&
            l.Contains("has_reference=false", StringComparison.Ordinal) &&
            l.Contains("token_overlap_f1=na", StringComparison.Ordinal));

        Assert.Contains("total_calls=12 passed_calls=12 pass_rate=1.000", summaryLines[0], StringComparison.Ordinal);

        // Raw note text must never appear in CLI output.
        Assert.DoesNotContain("Secret Note Title", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("false", "true", "true", "sk-test")]
    [InlineData("true", "false", "true", "sk-test")]
    [InlineData("true", "true", "false", "sk-test")]
    [InlineData("true", "true", "true", "")]
    public async Task LiveOpenAiModeFailsClosedWhenOptInOrCredentialsMissing(
        string live,
        string dataApproved,
        string controlsVerified,
        string apiKey)
    {
        await File.WriteAllBytesAsync(Path.Combine(_tempDir, "01.png"), MinimalPng);
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "image-text-spike",
                "--input-dir", _tempDir,
                "--provider", "openai",
                "--live", live,
                "--data-transmission-approved", dataApproved,
                "--provider-controls-verified", controlsVerified
            ],
            output,
            error,
            name => name == "OPENAI_API_KEY" ? apiKey : null);

        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("benchmark_stopped", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FakeModeRejectsLiveTrueFlag()
    {
        await File.WriteAllBytesAsync(Path.Combine(_tempDir, "01.png"), MinimalPng);
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "image-text-spike",
                "--input-dir", _tempDir,
                "--provider", "fake",
                "--live", "true"
            ],
            output,
            error,
            _ => null);

        Assert.Equal(2, exitCode);
        Assert.Contains("benchmark_stopped", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingInputDirectoryFailsWithExitCodeTwo()
    {
        var missingDir = Path.Combine(_tempDir, "does-not-exist");
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await ProviderBenchmarkCommand.RunAsync(
            [
                "--mode", "image-text-spike",
                "--input-dir", missingDir,
                "--provider", "fake"
            ],
            output,
            error,
            _ => null);

        Assert.Equal(2, exitCode);
        Assert.Contains("benchmark_stopped", error.ToString(), StringComparison.Ordinal);
    }
}
