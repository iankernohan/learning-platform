using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using PersonalLearning.Application.ImageTextExtraction;
using PersonalLearning.Infrastructure.ImageTextExtraction;

namespace ProviderBenchmark;

public sealed record ImageTextSpikeOptions(
    string InputDirectory,
    string Provider,
    bool Live,
    string Model,
    IReadOnlyList<string> ReasoningEfforts,
    IReadOnlyList<string> ImageDetails);

public sealed record ImageTextSpikeSample(
    string FileName,
    byte[] ImageBytes,
    string MimeType,
    string? ReferenceMarkdown);

public sealed record ImageTextSpikeCaseResult(
    string FileName,
    string ReasoningEffort,
    string ImageDetail,
    bool Passed,
    int AttemptCount,
    int? InputTokens,
    int? OutputTokens,
    long LatencyMs,
    bool HasIllegibleText,
    int WarningsCount,
    ImageTextMarkdownScore? Score,
    string? ErrorCode);

public sealed record ImageTextSpikeCellSummary(
    string ReasoningEffort,
    string ImageDetail,
    int Cases,
    int Passed,
    double PassRate,
    int TotalInputTokens,
    int TotalOutputTokens,
    double AvgLatencyMs,
    double? AvgTokenOverlapF1,
    double? AvgCharSimilarity,
    double? HeadingMatchRate,
    double? ListMatchRate);

public sealed record ImageTextSpikeReport(
    string Provider,
    string Model,
    IReadOnlyList<ImageTextSpikeCaseResult> Cases,
    IReadOnlyList<ImageTextSpikeCellSummary> CellSummaries,
    int TotalCalls,
    int PassedCalls,
    int TotalInputTokens,
    int TotalOutputTokens,
    double AvgLatencyMs);

public static class ImageTextSpikeRunner
{
    public const int MaxSpikeImages = 50;
    public const int MaxReferenceMarkdownBytes = 256 * 1024;

    private static readonly Dictionary<string, string> ExtensionToMimeType = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp"
    };

    private static readonly ImageTextMarkdownNormalizer Normalizer = new();

    public static IReadOnlyList<ImageTextSpikeSample> LoadSamples(string inputDirectory)
    {
        if (!Directory.Exists(inputDirectory))
        {
            throw new DirectoryNotFoundException($"Input directory not found: {inputDirectory}");
        }

        var imageFiles = Directory.EnumerateFiles(inputDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => ExtensionToMimeType.ContainsKey(Path.GetExtension(path)))
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToArray();

        if (imageFiles.Length == 0)
        {
            throw new InvalidOperationException(
                "No supported image files (.png, .jpg, .jpeg, .webp) were found in --input-dir.");
        }

        if (imageFiles.Length > MaxSpikeImages)
        {
            throw new InvalidOperationException(
                $"Image-text spike supports at most {MaxSpikeImages} images per run.");
        }

        var validator = new ImageFileValidator(
            new ImageTextExtractionOptions(
                maxImageBytes: OpenAiImageTextExtractorOptions.MaxSupportedInputBytes,
                maxPagesPerBatch: MaxSpikeImages));

        var samples = new List<ImageTextSpikeSample>(imageFiles.Length);
        foreach (var path in imageFiles)
        {
            var info = new FileInfo(path);
            if (info.Length == 0 || info.Length > OpenAiImageTextExtractorOptions.MaxSupportedInputBytes)
            {
                throw new InvalidOperationException(
                    $"Image '{Path.GetFileName(path)}' must be between 1 and {OpenAiImageTextExtractorOptions.MaxSupportedInputBytes} bytes.");
            }

            var bytes = File.ReadAllBytes(path);
            var ext = Path.GetExtension(path);
            var mimeType = ExtensionToMimeType[ext];
            validator.Validate(bytes, mimeType, subject: null, topic: null);

            string? referenceMarkdown = null;
            var referencePath = Path.ChangeExtension(path, ".md");
            if (File.Exists(referencePath))
            {
                var refInfo = new FileInfo(referencePath);
                if (refInfo.Length > MaxReferenceMarkdownBytes)
                {
                    throw new InvalidOperationException(
                        $"Reference Markdown '{Path.GetFileName(referencePath)}' exceeds {MaxReferenceMarkdownBytes} bytes.");
                }

                referenceMarkdown = File.ReadAllText(referencePath, Encoding.UTF8);
            }

            samples.Add(new ImageTextSpikeSample(
                FileName: Path.GetFileName(path),
                ImageBytes: bytes,
                MimeType: mimeType,
                ReferenceMarkdown: referenceMarkdown));
        }

        return samples;
    }

    public static async Task<ImageTextSpikeReport> RunAsync(
        ImageTextSpikeOptions options,
        string apiKey,
        Func<string, HttpMessageHandler>? createInnerHandler = null,
        CancellationToken cancellationToken = default)
    {
        var samples = LoadSamples(options.InputDirectory);
        var caseResults = new List<ImageTextSpikeCaseResult>(
            samples.Count * options.ReasoningEfforts.Count * options.ImageDetails.Count);

        foreach (var effort in options.ReasoningEfforts)
        {
            foreach (var detail in options.ImageDetails)
            {
                foreach (var sample in samples)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    using var handler = CreateHandler(options.Provider, sample, createInnerHandler);
                    using var httpClient = new HttpClient(handler, disposeHandler: false);

                    var extractorOptions = new OpenAiImageTextExtractorOptions(
                        DataTransmissionApproved: true,
                        ProviderControlsVerified: true,
                        MaxInputBytes: OpenAiImageTextExtractorOptions.MaxSupportedInputBytes,
                        MaxOutputTokens: 2048,
                        MaxRequestBytes: OpenAiImageTextExtractorOptions.MaxSupportedRequestBytes,
                        MaxResponseBytes: OpenAiImageTextExtractorOptions.MaxSupportedResponseBytes,
                        MaxRequestsPerProcess: 10,
                        MaxRetries: 1,
                        RequestTimeoutSeconds: 60,
                        Model: options.Model,
                        DefaultReasoningEffort: effort,
                        HighAccuracyReasoningEffort: effort,
                        ImageDetail: detail);

                    var extractor = new OpenAiImageTextExtractor(httpClient, apiKey, extractorOptions);

                    var stopwatch = Stopwatch.StartNew();
                    try
                    {
                        var result = await extractor.ExtractAsync(
                            new ImageTextExtractionRequest(
                                ImageBytes: sample.ImageBytes,
                                MimeType: sample.MimeType,
                                Subject: null,
                                Topic: null,
                                HighAccuracy: false),
                            cancellationToken);
                        stopwatch.Stop();

                        var normalized = Normalizer.Normalize(result.ExtractedMarkdown);
                        var score = ImageTextMarkdownScorer.Score(normalized, sample.ReferenceMarkdown);

                        caseResults.Add(new ImageTextSpikeCaseResult(
                            FileName: sample.FileName,
                            ReasoningEffort: effort,
                            ImageDetail: detail,
                            Passed: true,
                            AttemptCount: Math.Max(1, extractor.LastAttemptCount),
                            InputTokens: extractor.LastUsage?.InputTokens,
                            OutputTokens: extractor.LastUsage?.OutputTokens,
                            LatencyMs: stopwatch.ElapsedMilliseconds,
                            HasIllegibleText: result.HasIllegibleText,
                            WarningsCount: result.Warnings.Count,
                            Score: score,
                            ErrorCode: null));
                    }
                    catch (ImageTextExtractionProviderException ex)
                    {
                        stopwatch.Stop();
                        caseResults.Add(new ImageTextSpikeCaseResult(
                            FileName: sample.FileName,
                            ReasoningEffort: effort,
                            ImageDetail: detail,
                            Passed: false,
                            AttemptCount: Math.Max(1, extractor.LastAttemptCount),
                            InputTokens: extractor.LastUsage?.InputTokens,
                            OutputTokens: extractor.LastUsage?.OutputTokens,
                            LatencyMs: stopwatch.ElapsedMilliseconds,
                            HasIllegibleText: false,
                            WarningsCount: 0,
                            Score: null,
                            ErrorCode: ex.Code));
                    }
                }
            }
        }

        var cellSummaries = BuildCellSummaries(options, caseResults);
        var passedCalls = caseResults.Count(c => c.Passed);
        var totalInputTokens = caseResults.Sum(c => c.InputTokens ?? 0);
        var totalOutputTokens = caseResults.Sum(c => c.OutputTokens ?? 0);
        var avgLatency = caseResults.Count == 0 ? 0.0 : caseResults.Average(c => c.LatencyMs);

        return new ImageTextSpikeReport(
            Provider: options.Provider,
            Model: options.Model,
            Cases: caseResults,
            CellSummaries: cellSummaries,
            TotalCalls: caseResults.Count,
            PassedCalls: passedCalls,
            TotalInputTokens: totalInputTokens,
            TotalOutputTokens: totalOutputTokens,
            AvgLatencyMs: avgLatency);
    }

    public static void WriteReport(ImageTextSpikeReport report, TextWriter output)
    {
        foreach (var item in report.Cases)
        {
            var structure = item.Score?.ActualStructure;
            var hasRef = item.Score?.HasReference == true;

            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"image_text_case file={item.FileName} " +
                $"effort={item.ReasoningEffort} " +
                $"detail={item.ImageDetail} " +
                $"passed={FormatBool(item.Passed)} " +
                $"attempts={item.AttemptCount} " +
                $"input_tokens={FormatNullableInt(item.InputTokens)} " +
                $"output_tokens={FormatNullableInt(item.OutputTokens)} " +
                $"latency_ms={item.LatencyMs} " +
                $"has_illegible_text={FormatBool(item.HasIllegibleText)} " +
                $"warnings={item.WarningsCount} " +
                $"illegible_markers={structure?.IllegibleMarkerCount ?? 0} " +
                $"headings={structure?.HeadingCount ?? 0} " +
                $"bullets={structure?.BulletItemCount ?? 0} " +
                $"numbered={structure?.NumberedItemCount ?? 0} " +
                $"max_indent={structure?.MaxIndentLevel ?? 0} " +
                $"has_reference={FormatBool(hasRef)} " +
                $"heading_count_match={FormatNullableBool(item.Score?.HeadingCountMatch)} " +
                $"heading_levels_match={FormatNullableBool(item.Score?.HeadingLevelsMatch)} " +
                $"list_structure_match={FormatNullableBool(item.Score?.ListStructureMatch)} " +
                $"token_overlap_f1={FormatNullableDouble(item.Score?.TokenOverlapF1)} " +
                $"char_similarity={FormatNullableDouble(item.Score?.NormalizedCharSimilarity)} " +
                $"error={item.ErrorCode ?? "none"}"));
        }

        foreach (var cell in report.CellSummaries)
        {
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"image_text_cell_summary effort={cell.ReasoningEffort} " +
                $"detail={cell.ImageDetail} " +
                $"cases={cell.Cases} " +
                $"passed={cell.Passed} " +
                $"pass_rate={cell.PassRate:F3} " +
                $"total_input_tokens={cell.TotalInputTokens} " +
                $"total_output_tokens={cell.TotalOutputTokens} " +
                $"avg_latency_ms={cell.AvgLatencyMs:F1} " +
                $"avg_token_overlap_f1={FormatNullableDouble(cell.AvgTokenOverlapF1)} " +
                $"avg_char_similarity={FormatNullableDouble(cell.AvgCharSimilarity)} " +
                $"heading_match_rate={FormatNullableDouble(cell.HeadingMatchRate)} " +
                $"list_match_rate={FormatNullableDouble(cell.ListMatchRate)}"));
        }

        var overallPassRate = report.TotalCalls == 0 ? 0.0 : (double)report.PassedCalls / report.TotalCalls;
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"image_text_spike_summary provider={report.Provider} " +
            $"model={report.Model} " +
            $"total_calls={report.TotalCalls} " +
            $"passed_calls={report.PassedCalls} " +
            $"pass_rate={overallPassRate:F3} " +
            $"total_input_tokens={report.TotalInputTokens} " +
            $"total_output_tokens={report.TotalOutputTokens} " +
            $"avg_latency_ms={report.AvgLatencyMs:F1}"));
    }

    private static IReadOnlyList<ImageTextSpikeCellSummary> BuildCellSummaries(
        ImageTextSpikeOptions options,
        IReadOnlyList<ImageTextSpikeCaseResult> cases)
    {
        var summaries = new List<ImageTextSpikeCellSummary>(
            options.ReasoningEfforts.Count * options.ImageDetails.Count);

        foreach (var effort in options.ReasoningEfforts)
        {
            foreach (var detail in options.ImageDetails)
            {
                var cellCases = cases
                    .Where(c => c.ReasoningEffort == effort && c.ImageDetail == detail)
                    .ToArray();
                var passed = cellCases.Count(c => c.Passed);
                var passRate = cellCases.Length == 0 ? 0.0 : (double)passed / cellCases.Length;
                var inputTokens = cellCases.Sum(c => c.InputTokens ?? 0);
                var outputTokens = cellCases.Sum(c => c.OutputTokens ?? 0);
                var avgLatency = cellCases.Length == 0 ? 0.0 : cellCases.Average(c => c.LatencyMs);

                var scoredWithRef = cellCases
                    .Where(c => c.Passed && c.Score is { HasReference: true })
                    .Select(c => c.Score!)
                    .ToArray();

                double? avgF1 = scoredWithRef.Length > 0
                    ? scoredWithRef.Average(s => s.TokenOverlapF1!.Value)
                    : null;
                double? avgSim = scoredWithRef.Length > 0
                    ? scoredWithRef.Average(s => s.NormalizedCharSimilarity!.Value)
                    : null;
                double? headingMatchRate = scoredWithRef.Length > 0
                    ? scoredWithRef.Average(s => s.HeadingLevelsMatch == true ? 1.0 : 0.0)
                    : null;
                double? listMatchRate = scoredWithRef.Length > 0
                    ? scoredWithRef.Average(s => s.ListStructureMatch == true ? 1.0 : 0.0)
                    : null;

                summaries.Add(new ImageTextSpikeCellSummary(
                    ReasoningEffort: effort,
                    ImageDetail: detail,
                    Cases: cellCases.Length,
                    Passed: passed,
                    PassRate: passRate,
                    TotalInputTokens: inputTokens,
                    TotalOutputTokens: outputTokens,
                    AvgLatencyMs: avgLatency,
                    AvgTokenOverlapF1: avgF1,
                    AvgCharSimilarity: avgSim,
                    HeadingMatchRate: headingMatchRate,
                    ListMatchRate: listMatchRate));
            }
        }

        return summaries;
    }

    private static HttpMessageHandler CreateHandler(
        string provider,
        ImageTextSpikeSample sample,
        Func<string, HttpMessageHandler>? createInnerHandler)
    {
        if (createInnerHandler is not null)
        {
            return createInnerHandler("image-text-spike");
        }

        if (provider == "fake")
        {
            return new FakeImageTextHttpHandler(sample);
        }

        return new HttpClientHandler();
    }

    private static string FormatBool(bool value) => value ? "true" : "false";

    private static string FormatNullableBool(bool? value) =>
        value.HasValue ? FormatBool(value.Value) : "na";

    private static string FormatNullableInt(int? value) =>
        value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "na";

    private static string FormatNullableDouble(double? value) =>
        value.HasValue ? value.Value.ToString("F3", CultureInfo.InvariantCulture) : "na";

    private sealed class FakeImageTextHttpHandler(ImageTextSpikeSample sample) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var requestJson = request.Content is null
                ? "{}"
                : await request.Content.ReadAsStringAsync(cancellationToken);

            using var doc = JsonDocument.Parse(requestJson);
            var root = doc.RootElement;
            var model = root.TryGetProperty("model", out var modelProp)
                ? modelProp.GetString() ?? OpenAiImageTextExtractor.Model
                : OpenAiImageTextExtractor.Model;
            var effort = root.TryGetProperty("reasoning", out var reasoningProp) &&
                         reasoningProp.TryGetProperty("effort", out var effortProp)
                ? effortProp.GetString() ?? "none"
                : "none";
            var detail = "auto";
            if (root.TryGetProperty("input", out var inputProp) &&
                inputProp.ValueKind == JsonValueKind.Array &&
                inputProp.GetArrayLength() > 1 &&
                inputProp[1].TryGetProperty("content", out var contentProp) &&
                contentProp.ValueKind == JsonValueKind.Array &&
                contentProp.GetArrayLength() > 1 &&
                contentProp[1].TryGetProperty("detail", out var detailProp))
            {
                detail = detailProp.GetString() ?? "auto";
            }

            var markdown = sample.ReferenceMarkdown ?? "# Synthetic Note\n\n- Key point\n  - Detail";
            var hasIllegible = markdown.Contains("[illegible]", StringComparison.OrdinalIgnoreCase);
            var warnings = hasIllegible
                ? new[] { "Synthetic illegible region marker detected." }
                : Array.Empty<string>();

            var detailInputTokens = detail switch
            {
                "low" => 180,
                "high" => 720,
                _ => 420
            };
            var effortOutputTokens = effort switch
            {
                "low" => 95,
                "medium" => 130,
                "high" => 170,
                _ => 65
            };

            var innerJson = JsonSerializer.Serialize(new
            {
                extracted_markdown = markdown,
                warnings,
                has_illegible_text = hasIllegible
            });

            var responsePayload = JsonSerializer.Serialize(new
            {
                status = "completed",
                model = $"{model}-fake",
                usage = new
                {
                    input_tokens = detailInputTokens,
                    output_tokens = effortOutputTokens
                },
                output = new object[]
                {
                    new
                    {
                        content = new object[]
                        {
                            new
                            {
                                type = "output_text",
                                text = innerJson
                            }
                        }
                    }
                }
            });

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responsePayload, Encoding.UTF8, "application/json")
            };
        }
    }
}
