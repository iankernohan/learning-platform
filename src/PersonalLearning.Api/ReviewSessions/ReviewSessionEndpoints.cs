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
        sessions.MapPost("/{sessionId:guid}/end", EndSessionAsync)
            .Produces<ReviewSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);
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
                .ToArray(),
            summary.UpcomingNewCount,
            summary.CappedNewCount,
            summary.NextDueAt));
    }

    private static async Task<IResult> StartOrResumeDailyAsync(
        HttpRequest httpRequest,
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        Guid? conceptId = null;
        var includeEarlyNew = false;
        if (httpRequest.ContentLength is > 0 ||
            (httpRequest.ContentLength is null && httpRequest.HasJsonContentType()))
        {
            try
            {
                var request = await httpRequest.ReadFromJsonAsync<StartReviewSessionRequest>(
                    JsonOptions,
                    cancellationToken);
                conceptId = request?.ConceptId;
                includeEarlyNew = request?.IncludeEarlyNew ?? false;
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

        var snapshot = await service.StartOrResumeDailySnapshotAsync(
            timeProvider.GetUtcNow(),
            cancellationToken,
            conceptId,
            includeEarlyNew);
        return snapshot is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(ToResponse(snapshot));
    }

    private static async Task<IResult> EndSessionAsync(
        Guid sessionId,
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var snapshot = await service.EndSnapshotAsync(sessionId, timeProvider.GetUtcNow(), cancellationToken);
        return snapshot is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(snapshot));
    }

    private static async Task<IResult> GetAsync(
        Guid sessionId,
        ReviewSessionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var snapshot = await service.GetSessionSnapshotAsync(
            sessionId,
            timeProvider.GetUtcNow(),
            cancellationToken);
        return snapshot is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(snapshot));
    }

    private static async Task<IResult> SubmitAnswerAsync(
        Guid sessionId,
        SubmitReviewAnswerRequest request,
        ReviewSessionService service,
        TimeProvider timeProvider,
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
            var snapshot = await service.SubmitAnswerSnapshotAsync(
                sessionId,
                request.SessionItemId,
                request.Answer,
                request.IsFollowUp,
                timeProvider.GetUtcNow(),
                cancellationToken);
            return snapshot is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(ToResponse(snapshot));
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

        var confirmation = await service.ConfirmRatingWithDetailsAsync(
            sessionId,
            request.SessionItemId,
            rating,
            timeProvider.GetUtcNow(),
            cancellationToken);
        if (confirmation.Result == ReviewConfirmationResult.NotFound)
        {
            return TypedResults.NotFound();
        }

        if (confirmation.Result == ReviewConfirmationResult.Conflict)
        {
            return TypedResults.Conflict(new { message = "Submit and review feedback before confirming a rating." });
        }

        return confirmation.Snapshot is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(confirmation.Snapshot));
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
            var resultingSchedule = TryParseSchedulingState(log.SchedulingStateJson);
            return new ReviewHistoryItemResponse(
                log.Id,
                log.RetrievalItemId,
                log.ReviewedAt,
                log.Prompt,
                log.ExerciseType.ToString(),
                log.Answer,
                log.FollowUpAnswer,
                ToResponse(evaluation),
                log.ConfirmedRating,
                resultingSchedule?.Due.ToUniversalTime(),
                resultingSchedule?.State.ToString());
        }).ToArray()));
    }

    private static SchedulingState? TryParseSchedulingState(string? schedulingStateJson)
    {
        if (string.IsNullOrWhiteSpace(schedulingStateJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SchedulingState>(schedulingStateJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ReviewSessionResponse ToResponse(ReviewSessionSnapshot snapshot)
    {
        var session = snapshot.Session;
        var orderedItems = session.Items.OrderBy(item => item.Order).ToArray();
        var current = session.CompletedAt is null &&
                      session.CurrentItemIndex >= 0 &&
                      session.CurrentItemIndex < orderedItems.Length
            ? orderedItems[session.CurrentItemIndex]
            : null;
        var followUpTurns = string.IsNullOrWhiteSpace(current?.FollowUpTurnsJson)
            ? null
            : JsonSerializer.Deserialize<ReviewFollowUpTurn[]>(current.FollowUpTurnsJson, JsonOptions);

        CurrentItemScheduleResponse? scheduleResponse = null;
        IReadOnlyDictionary<string, RatingPreviewResponse>? ratingPreviews = null;
        if (snapshot.CurrentItemSchedule is { } currentSchedule)
        {
            var state = currentSchedule.State;
            scheduleResponse = new CurrentItemScheduleResponse(
                state.State.ToString(),
                state.Due.ToUniversalTime(),
                state.LastReview?.ToUniversalTime(),
                state.Stability,
                state.Difficulty,
                currentSchedule.Retrievability);
            ratingPreviews = currentSchedule.RatingPreviews.ToDictionary(
                entry => entry.Key.ToString(),
                entry => new RatingPreviewResponse(
                    entry.Value.NextDueAt,
                    entry.Value.IntervalDays,
                    entry.Value.IntervalHours));
        }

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
                        JsonOptions)!),
                followUpTurns,
                scheduleResponse,
                ratingPreviews);
        var progress = new ReviewSessionProgressResponse(
            current is null ? null : current.Order + 1,
            orderedItems.Count(item => item.CompletedAt is not null),
            orderedItems.Length);
        var lastConfirmedSchedule = snapshot.LastConfirmedSchedule is { } confirmed
            ? new ConfirmedScheduleResponse(
                confirmed.State.State.ToString(),
                confirmed.State.Due.ToUniversalTime(),
                confirmed.State.Stability,
                confirmed.State.Difficulty,
                confirmed.Rating.ToString(),
                confirmed.ReviewedAt)
            : null;
        return new ReviewSessionResponse(
            session.Id,
            session.StartedAt,
            session.CompletedAt,
            currentItem,
            progress,
            lastConfirmedSchedule,
            snapshot.RemainingDueCount);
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
                "Important point to include",
                evaluation.ContractVersion),
            AnswerEvaluationFeedbackFormatter.FormatFindings(
                evaluation.Misconceptions,
                "Review this misconception against the approved material",
                evaluation.ContractVersion),
            evaluation.EvidenceUsed,
            AnswerEvaluationFeedbackFormatter.FormatFeedback(evaluation),
            evaluation.SuggestedRating.ToString(),
            evaluation.Confidence,
            followUpQuestion,
            followUpQuestion is not null);
    }
}
