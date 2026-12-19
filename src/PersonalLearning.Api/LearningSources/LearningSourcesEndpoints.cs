using PersonalLearning.Api.Operations;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Api.LearningSources;

public static class LearningSourcesEndpoints
{
    public static RouteGroupBuilder MapLearningSources(this RouteGroupBuilder api)
    {
        var sources = api.MapGroup("/sources");

        sources.MapPost("", CreateAsync)
            .Produces<LearningSourceResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();
        sources.MapPost("/capture-and-process", CaptureAndProcessAsync)
            .Produces<CaptureAndProcessResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem();
        sources.MapGet("", ListAsync)
            .Produces<LearningSourceCollectionResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem();
        sources.MapDelete("/{id:guid}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        return api;
    }

    private static async Task<IResult> CreateAsync(
        CreateLearningSourceRequest? request,
        LearningSourceService service,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.OriginalText))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["originalText"] = ["Original text must not be empty."]
            });
        }

        var source = await service.CreateAsync(
            request.OriginalText,
            request.Subject,
            request.Topic,
            request.Source,
            request.Tags,
            cancellationToken);

        return TypedResults.Created(
            "/api/v1/sources",
            ToResponse(source));
    }

    private static async Task<IResult> CaptureAndProcessAsync(
        CreateLearningSourceRequest? request,
        CaptureAndProcessService service,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.OriginalText))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["originalText"] = ["Original text must not be empty."]
            });
        }

        var result = await service.CaptureAndProcessAsync(
            request.OriginalText,
            request.Subject,
            request.Topic,
            request.Source,
            request.Tags,
            cancellationToken);

        var workflow = result.Extracted ? "RetrievalItemGeneration" : "KnowledgeProcessing";
        if (result.ConsentRequired)
        {
            OperationalLogging.LogWorkflowWarning(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                workflow,
                "ConsentRequired",
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }
        else if (result.AiUnavailable)
        {
            OperationalLogging.LogWorkflowWarning(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                workflow,
                "ProviderUnavailable",
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }
        else if (result.ValidationReason is { } validationReason)
        {
            OperationalLogging.LogWorkflowValidationWarning(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                workflow,
                "ValidationFailed",
                validationReason.ToString(),
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }
        else if (result.RetrievalProviderDiagnostics is { } providerDiagnostics)
        {
            OperationalLogging.LogWorkflowProviderWarning(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                "RetrievalItemGeneration",
                result.RetrievalFailureCode ?? "ProviderFailed",
                providerDiagnostics.ProviderCode,
                providerDiagnostics.ProviderStatusCode,
                providerDiagnostics.ProviderErrorType,
                providerDiagnostics.ProviderErrorCode,
                providerDiagnostics.ProviderErrorParam,
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }
        else if (result.RetrievalValidationReason is { } retrievalValidationReason)
        {
            OperationalLogging.LogWorkflowValidationWarning(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                "RetrievalItemGeneration",
                result.RetrievalFailureCode ?? "ValidationFailed",
                retrievalValidationReason.ToString(),
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }
        else if (result.RetrievalFailureCode is { } retrievalFailureCode)
        {
            OperationalLogging.LogWorkflowWarning(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                "RetrievalItemGeneration",
                retrievalFailureCode,
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }
        else if (result.ProcessingError is not null)
        {
            OperationalLogging.LogWorkflowError(
                loggerFactory.CreateLogger(OperationalLogging.CategoryName),
                workflow,
                "WorkflowFailed",
                StatusCodes.Status200OK,
                httpContext.TraceIdentifier);
        }

        return TypedResults.Ok(new CaptureAndProcessResponse(
            ToResponse(result.Source),
            result.Saved,
            result.Extracted,
            result.ItemsGenerated,
            result.NeedsReviewCount,
            result.AiUnavailable,
            result.ConsentRequired,
            result.ProcessingError));
    }

    private static async Task<IResult> ListAsync(
        int? offset,
        int? limit,
        string? q,
        string? status,
        LearningSourceService service,
        CancellationToken cancellationToken)
    {
        var pageOffset = offset ?? 0;
        var pageLimit = limit ?? 20;
        var trimmedQuery = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        var errors = new Dictionary<string, string[]>();

        if (pageOffset < 0)
        {
            errors[nameof(offset)] = ["Offset must not be negative."];
        }

        if (pageLimit is < 1 or > 100)
        {
            errors[nameof(limit)] = ["Limit must be between 1 and 100."];
        }

        if (trimmedQuery is not null && trimmedQuery.Length > 200)
        {
            errors[nameof(q)] = ["Search query must be 200 characters or fewer."];
        }

        if (!TryParseStatusFilter(status, out var statusFilter))
        {
            errors[nameof(status)] = ["Status must be one of: all, needs-review, unprocessed, ready."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var filter = trimmedQuery is not null || statusFilter != LearningSourceStatusFilter.All
            ? new LearningSourceListFilter(trimmedQuery, statusFilter)
            : null;

        var page = await service.ListSummariesAsync(pageOffset, pageLimit, filter, cancellationToken);
        return TypedResults.Ok(new LearningSourceCollectionResponse(
            page.Items.Select(ToResponse).ToArray(),
            page.Offset,
            page.Limit,
            page.TotalCount));
    }

    private static bool TryParseStatusFilter(string? raw, out LearningSourceStatusFilter statusFilter)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            statusFilter = LearningSourceStatusFilter.All;
            return true;
        }

        if (raw.Equals("needs-review", StringComparison.OrdinalIgnoreCase))
        {
            statusFilter = LearningSourceStatusFilter.NeedsReview;
            return true;
        }

        if (raw.Equals("unprocessed", StringComparison.OrdinalIgnoreCase))
        {
            statusFilter = LearningSourceStatusFilter.Unprocessed;
            return true;
        }

        if (raw.Equals("ready", StringComparison.OrdinalIgnoreCase))
        {
            statusFilter = LearningSourceStatusFilter.Ready;
            return true;
        }

        statusFilter = LearningSourceStatusFilter.All;
        return false;
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        LearningSourceService service,
        CancellationToken cancellationToken)
    {
        var deleted = await service.DeleteAsync(id, cancellationToken);
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static LearningSourceResponse ToResponse(LearningSource source)
    {
        return new LearningSourceResponse(
            source.Id,
            source.OriginalContent,
            source.Subject,
            source.Topic,
            source.Source,
            source.Tags,
            source.CreatedAt,
            source.ProcessingStatus.ToString(),
            source.ProcessingAttemptCount,
            source.LastProcessingAttemptAt,
            source.ProcessingErrorCode);
    }

    private static LearningSourceResponse ToResponse(LearningSourceSummary summary)
    {
        var source = summary.Source;
        return new LearningSourceResponse(
            source.Id,
            source.OriginalContent,
            source.Subject,
            source.Topic,
            source.Source,
            source.Tags,
            source.CreatedAt,
            source.ProcessingStatus.ToString(),
            source.ProcessingAttemptCount,
            source.LastProcessingAttemptAt,
            source.ProcessingErrorCode,
            summary.ConceptCount,
            summary.NeedsReviewCount,
            summary.ActiveRetrievalItemCount,
            summary.ReviewCount,
            summary.NextDueAt);
    }
}
