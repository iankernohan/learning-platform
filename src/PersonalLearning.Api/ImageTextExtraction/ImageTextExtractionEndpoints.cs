using Microsoft.AspNetCore.Http.Features;
using PersonalLearning.Api.Operations;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.ImageTextExtraction;

namespace PersonalLearning.Api.ImageTextExtraction;

public static class ImageTextExtractionEndpoints
{
    private const int MultipartOverheadBytes = 65_536;

    public static RouteGroupBuilder MapImageTextExtraction(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/image-text-extraction");

        group.MapGet("/status", GetStatus)
            .Produces<ImageTextExtractionStatusResponse>(StatusCodes.Status200OK);

        group.MapPost("/extract", ExtractAsync)
            .DisableAntiforgery()
            .Produces<ImageTextExtractionResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return api;
    }

    private static IResult GetStatus(
        IImageTextExtractor extractor,
        ImageTextExtractionOptions options)
    {
        var enabled = extractor is not UnavailableImageTextExtractor;
        return TypedResults.Ok(new ImageTextExtractionStatusResponse(
            enabled,
            options.MaxImageBytes,
            options.MaxPagesPerBatch,
            ImageTextExtractionOptions.AllowedMimeTypes));
    }

    private static async Task<IResult> ExtractAsync(
        HttpContext httpContext,
        ImageTextExtractionService service,
        ImageTextExtractionOptions options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);
        var maxBodyBytes = (long)options.MaxImageBytes + MultipartOverheadBytes;
        var maxRequestFeature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (maxRequestFeature is { IsReadOnly: false })
        {
            maxRequestFeature.MaxRequestBodySize = maxBodyBytes;
        }

        if (httpContext.Request.ContentLength > maxBodyBytes)
        {
            return TypedResults.Problem(
                $"Request payload exceeds the maximum allowed {options.MaxImageBytes} byte image limit.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        if (!httpContext.Request.HasFormContentType)
        {
            return TypedResults.Problem(
                "A multipart/form-data request containing an 'image' file is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var formOptions = new FormOptions
        {
            MemoryBufferThreshold = options.MaxImageBytes + MultipartOverheadBytes,
            BufferBodyLengthLimit = maxBodyBytes,
            MultipartBodyLengthLimit = maxBodyBytes,
            ValueCountLimit = 16
        };

        IFormCollection form;
        try
        {
            var formFeature = new FormFeature(httpContext.Request, formOptions);
            form = await formFeature.ReadFormAsync(cancellationToken);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TypedResults.Problem(
                $"Request payload exceeds the maximum allowed {options.MaxImageBytes} byte image limit.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }
        catch (InvalidDataException exception) when (
            exception.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.Problem(
                $"Request payload exceeds the maximum allowed {options.MaxImageBytes} byte image limit.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException)
        {
            return TypedResults.Problem(
                "The multipart/form-data request could not be parsed.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var imageFile = form.Files.GetFile("image");
        if (imageFile is null)
        {
            return TypedResults.Problem(
                "An 'image' form file is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (imageFile.Length == 0)
        {
            return TypedResults.Problem(
                "An image file with non-empty content is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (imageFile.Length > options.MaxImageBytes)
        {
            return TypedResults.Problem(
                $"Image size exceeds the maximum allowed {options.MaxImageBytes} bytes.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        var highAccuracy = false;
        var rawHighAccuracy = form["highAccuracy"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(rawHighAccuracy) &&
            !bool.TryParse(rawHighAccuracy.Trim(), out highAccuracy))
        {
            return TypedResults.Problem(
                "The 'highAccuracy' form field must be a valid boolean.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var subject = form["subject"].FirstOrDefault();
        var topic = form["topic"].FirstOrDefault();

        byte[]? imageBytes;
        await using (var stream = imageFile.OpenReadStream())
        {
            imageBytes = await ReadBoundedBytesAsync(stream, options.MaxImageBytes, cancellationToken);
        }

        if (imageBytes is null)
        {
            return TypedResults.Problem(
                $"Image size exceeds the maximum allowed {options.MaxImageBytes} bytes.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        try
        {
            var result = await service.ExtractAsync(
                imageBytes,
                imageFile.ContentType,
                subject,
                topic,
                highAccuracy,
                cancellationToken);

            return TypedResults.Ok(new ImageTextExtractionResponse(
                result.ExtractedMarkdown,
                result.Warnings,
                result.HasIllegibleText));
        }
        catch (InvalidImageFileException exception)
        {
            var statusCode = exception.Error switch
            {
                ImageFileValidationError.EmptyFile => StatusCodes.Status400BadRequest,
                ImageFileValidationError.FileTooLarge => StatusCodes.Status413PayloadTooLarge,
                ImageFileValidationError.UnsupportedMediaType => StatusCodes.Status415UnsupportedMediaType,
                ImageFileValidationError.InvalidImageSignature => StatusCodes.Status415UnsupportedMediaType,
                _ => StatusCodes.Status400BadRequest
            };

            return TypedResults.Problem(exception.Message, statusCode: statusCode);
        }
        catch (ProviderConsentRequiredException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ImageTextExtraction",
                "ConsentRequired",
                StatusCodes.Status428PreconditionRequired,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Review and accept the current AI provider disclosure before extracting text from images.",
                statusCode: StatusCodes.Status428PreconditionRequired);
        }
        catch (ImageTextExtractionUnavailableException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ImageTextExtraction",
                "ProviderUnavailable",
                StatusCodes.Status503ServiceUnavailable,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Image text extraction is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (ImageTextExtractionValidationException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ImageTextExtraction",
                "ValidationFailed",
                StatusCodes.Status422UnprocessableEntity,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "The image text extractor returned an invalid response.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (ImageTextExtractionProviderException)
        {
            OperationalLogging.LogWorkflowError(
                logger,
                "ImageTextExtraction",
                "ProviderFailed",
                StatusCodes.Status502BadGateway,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Image text extraction failed.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<byte[]?> ReadBoundedBytesAsync(
        Stream stream,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        using var memoryStream = new MemoryStream(capacity: Math.Min(maxBytes, 65_536));
        var buffer = new byte[16_384];
        var totalRead = 0;

        while (true)
        {
            var bytesRead = await stream.ReadAsync(buffer, cancellationToken);
            if (bytesRead == 0)
            {
                break;
            }

            totalRead += bytesRead;
            if (totalRead > maxBytes)
            {
                return null;
            }

            memoryStream.Write(buffer, 0, bytesRead);
        }

        return memoryStream.ToArray();
    }
}

public sealed record ImageTextExtractionStatusResponse(
    bool Enabled,
    int MaxImageBytes,
    int MaxPagesPerBatch,
    IReadOnlyList<string> AllowedMimeTypes);

public sealed record ImageTextExtractionResponse(
    string ExtractedMarkdown,
    IReadOnlyList<string> Warnings,
    bool HasIllegibleText);
