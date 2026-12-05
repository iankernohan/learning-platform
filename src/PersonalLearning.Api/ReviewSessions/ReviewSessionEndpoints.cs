using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Api.Operations;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Api.ReviewSessions;

public static class ReviewSessionEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static RouteGroupBuilder MapReviewSessions(this RouteGroupBuilder api)
    {
        var sessions = api.MapGroup("/review-sessions");
        sessions.MapGet("/due", GetDueSummaryAsync)
            .Produces<DueReviewsResponse>(StatusCodes.Status200OK);
        sessions.MapPost("/daily", StartOrResumeDailyAsync)
            .Produces<ReviewSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest);
        sessions.MapPost("/{sessionId:guid}/answers", SubmitAnswerAsync)
            .Produces<ReviewSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        sessions.MapPost("/{sessionId:guid}/confirm", ConfirmRatingAsync)
            .Produces<ReviewSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
        sessions.MapGet("/history", GetHistoryAsync)
            .Produces<ReviewHistoryResponse>(StatusCodes.Status200OK);
        sessions.MapGet("/{sessionId:guid}", GetAsync)
            .Produces<ReviewSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);
        return api;
    }

    private static async Task<IResult> GetDueSummaryAsync(
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var summary = await service.GetDueSummaryAsync(timeProvider.GetUtcNow(), cancellationToken);
        return TypedResults.Ok(new DueReviewsResponse(
            summary.TotalDueCount,
            summary.OverdueCount,
            summary.NewCount,
            summary.EstimatedSessionLimit,
            summary.RemainingBacklogCount,
            summary.Topics
                .Select(topic => new DueTopicResponse(
                    topic.ConceptId,
                    topic.ConceptName,
                    topic.Subject,
                    topic.Topic,
                    topic.DueCount,
                    topic.OverdueCount,
                    topic.NewCount,
                    topic.EarliestDueAt,
                    topic.LowestRetrievability))
                .ToArray()));
    }

    private static async Task<IResult> StartOrResumeDailyAsync(
        HttpRequest httpRequest,
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        Guid? conceptId = null;
        if (httpRequest.ContentLength is > 0 ||
            (httpRequest.ContentLength is null && httpRequest.HasJsonContentType()))
        {
            try
            {
                var request = await httpRequest.ReadFromJsonAsync<StartReviewSessionRequest>(
                    JsonOptions,
                    cancellationToken);
                conceptId = request?.ConceptId;
            }
            catch (JsonException)
            {
                return TypedResults.BadRequest(new { message = "The review session request body is invalid." });
            }
        }

        if (conceptId == Guid.Empty)
        {
            return TypedResults.BadRequest(new { message = "A non-empty conceptId is required when filtering by concept." });
        }

        var session = await service.StartOrResumeDailyAsync(
            timeProvider.GetUtcNow(),
            cancellationToken,
            conceptId);
        return session is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(ToResponse(session));
    }

    private static async Task<IResult> GetAsync(
        Guid sessionId,
        ReviewSessionService service,
        CancellationToken cancellationToken)
    {
        var session = await service.GetAsync(sessionId, cancellationToken);
        return session is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(session));
    }

    private static async Task<IResult> SubmitAnswerAsync(
        Guid sessionId,
        SubmitReviewAnswerRequest request,
        ReviewSessionService service,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (request.SessionItemId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Answer) ||
            request.Answer.Length > ReviewSessionItem.MaximumAnswerLength)
        {
            return TypedResults.BadRequest(new { message = "A non-empty answer of at most 10,000 characters is required." });
        }

        var logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);
        try
        {
            var session = await service.SubmitAnswerAsync(
                sessionId,
                request.SessionItemId,
                request.Answer,
                request.IsFollowUp,
                cancellationToken);
            return session is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(ToResponse(session));
        }
        catch (AnswerEvaluationUnavailableException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ReviewEvaluation",
                "ProviderUnavailable",
                StatusCodes.Status503ServiceUnavailable,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Answer evaluation is currently unavailable. Your answer was not submitted and your schedule is unchanged.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (ProviderConsentRequiredException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ReviewEvaluation",
                "ConsentRequired",
                StatusCodes.Status428PreconditionRequired,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Review and accept the current AI provider disclosure before submitting an answer for evaluation.",
                statusCode: StatusCodes.Status428PreconditionRequired);
        }
        catch (InvalidAnswerEvaluationException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ReviewEvaluation",
                "ValidationFailed",
                StatusCodes.Status502BadGateway,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "The evaluation could not be validated. No review was recorded; please try again.",
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (AnswerEvaluationProviderException)
        {
            OperationalLogging.LogWorkflowError(
                logger,
                "ReviewEvaluation",
                "ProviderFailed",
                StatusCodes.Status502BadGateway,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Answer evaluation failed. No review was recorded; please try again.",
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (ReviewSessionConflictException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "ReviewEvaluation",
                "SessionConflict",
                StatusCodes.Status409Conflict,
                httpContext.TraceIdentifier);
            return TypedResults.Conflict(new { message = "This review item is no longer current. Resume the session to continue." });
        }
    }

    private static async Task<IResult> ConfirmRatingAsync(
        Guid sessionId,
        ConfirmReviewRatingRequest request,
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (request.SessionItemId == Guid.Empty ||
            !Enum.TryParse<SchedulingRating>(request.Rating, ignoreCase: false, out var rating) ||
            !Enum.IsDefined(rating))
        {
            return TypedResults.BadRequest(new { message = "Choose Again, Hard, Good, or Easy." });
        }

        var result = await service.ConfirmRatingAsync(
            sessionId,
            request.SessionItemId,
            rating,
            timeProvider.GetUtcNow(),
            cancellationToken);
        if (result == ReviewConfirmationResult.NotFound)
        {
            return TypedResults.NotFound();
        }

        if (result == ReviewConfirmationResult.Conflict)
        {
            return TypedResults.Conflict(new { message = "Submit and review feedback before confirming a rating." });
        }

        var session = await service.GetAsync(sessionId, cancellationToken);
        return session is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(session));
    }

    private static async Task<IResult> GetHistoryAsync(
        int? limit,
        ReviewSessionService service,
        CancellationToken cancellationToken)
    {
        var history = await service.GetHistoryAsync(limit ?? 20, cancellationToken);
        return TypedResults.Ok(new ReviewHistoryResponse(history.Select(log =>
        {
            var evaluation = JsonSerializer.Deserialize<AnswerEvaluationResult>(
                log.EvaluationJson,
                JsonOptions)!;
            return new ReviewHistoryItemResponse(
                log.Id,
                log.RetrievalItemId,
                log.ReviewedAt,
                log.Prompt,
                log.ExerciseType.ToString(),
                log.Answer,
                log.FollowUpAnswer,
                ToResponse(evaluation),
                log.ConfirmedRating);
        }).ToArray()));
    }

    private static ReviewSessionResponse ToResponse(ReviewSession session)
    {
        var orderedItems = session.Items.OrderBy(item => item.Order).ToArray();
        var current = session.CompletedAt is null &&
                      session.CurrentItemIndex >= 0 &&
                      session.CurrentItemIndex < orderedItems.Length
            ? orderedItems[session.CurrentItemIndex]
            : null;
        var currentItem = current is null
            ? null
            : new ReviewSessionCurrentItemResponse(
                current.Id,
                current.RetrievalItemId,
                current.Prompt,
                current.ExerciseType.ToString(),
                current.IsNew,
                current.Order,
                current.Answer,
                current.FollowUpAnswer,
                current.EvaluationJson is null
                    ? null
                    : ToResponse(JsonSerializer.Deserialize<AnswerEvaluationResult>(
                        current.EvaluationJson,
                        JsonOptions)!));
        var progress = new ReviewSessionProgressResponse(
            current is null ? null : current.Order + 1,
            orderedItems.Count(item => item.CompletedAt is not null),
            orderedItems.Length);
        var response = new ReviewSessionResponse(
            session.Id,
            session.StartedAt,
            session.CompletedAt,
            currentItem,
            progress,
            []);
        var evaluation = currentItem?.Evaluation;
        var presentation = new A2uiReviewPresentation(
            session.Id,
            currentItem?.Prompt,
            currentItem?.ExerciseType,
            progress.CurrentItemNumber,
            progress.CompletedItems,
            progress.TotalItems,
            currentItem?.Answer,
            currentItem?.FollowUpAnswer,
            evaluation?.FollowUpQuestion,
            evaluation?.Feedback,
            evaluation?.EvidenceUsed ?? [],
            evaluation?.Omissions.Select(finding => finding.Description).ToArray() ?? [],
            evaluation?.Misconceptions
                .Select(finding => new A2uiReviewMisconception(finding.Description, finding.LearnerAnswerQuote))
                .ToArray() ?? [],
            evaluation?.SuggestedRating.ToString(),
            evaluation?.Correctness.ToString(),
            evaluation?.Completeness?.ToString(),
            evaluation?.ConceptualUnderstanding?.ToString(),
            evaluation?.Relevance?.ToString());
        return response with
        {
            A2ui = [A2uiReviewPresentationBuilder.Build(presentation)]
        };
    }

    private static AnswerEvaluationResponse ToResponse(AnswerEvaluationResult evaluation)
    {
        var followUpQuestion = AnswerEvaluationFollowUpFormatter.Format(evaluation);
        return new(
            evaluation.Correctness.ToString(),
            evaluation.Completeness?.ToString(),
            evaluation.ConceptualUnderstanding?.ToString(),
            evaluation.Relevance?.ToString(),
            AnswerEvaluationFeedbackFormatter.FormatFindings(
                evaluation.Omissions,
                "Important point to include"),
            AnswerEvaluationFeedbackFormatter.FormatFindings(
                evaluation.Misconceptions,
                "Review this misconception against the approved material"),
            evaluation.EvidenceUsed,
            AnswerEvaluationFeedbackFormatter.FormatFeedback(evaluation),
            evaluation.SuggestedRating.ToString(),
            evaluation.Confidence,
            followUpQuestion,
            followUpQuestion is not null);
    }
}
