using PersonalLearning.Api.Operations;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Api.RetrievalItems;

public static class RetrievalItemEndpoints
{
    public static RouteGroupBuilder MapRetrievalItems(this RouteGroupBuilder api)
    {
        var sources = api.MapGroup("/sources");
        sources.MapPost("/{sourceId:guid}/retrieval-items", GenerateAsync)
            .Produces<IReadOnlyList<RetrievalItemResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        sources.MapGet("/{sourceId:guid}/retrieval-items", GetBySourceAsync)
            .Produces<IReadOnlyList<RetrievalItemResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        var items = api.MapGroup("/retrieval-items");
        items.MapGet("/{itemId:guid}", GetByIdAsync)
            .Produces<RetrievalItemResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);
        items.MapPatch("/{itemId:guid}", UpdateAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        items.MapPost("/{itemId:guid}/deactivate", (Guid itemId, RetrievalItemManagementService service, CancellationToken token) =>
            SetActiveAsync(itemId, false, service, token))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        items.MapPost("/{itemId:guid}/reactivate", (Guid itemId, RetrievalItemManagementService service, CancellationToken token) =>
            SetActiveAsync(itemId, true, service, token))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return api;
    }

    private static async Task<IResult> UpdateAsync(
        Guid itemId,
        UpdateRetrievalItemRequest? request,
        RetrievalItemManagementService service,
        CancellationToken cancellationToken)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Prompt) ||
            request.Prompt.Length > RetrievalItem.MaximumPromptLength ||
            !Enum.TryParse<RetrievalExerciseType>(request.ExerciseType, ignoreCase: false, out var exerciseType) ||
            !Enum.IsDefined(exerciseType) ||
            Enum.GetName(exerciseType) != request.ExerciseType ||
            string.IsNullOrWhiteSpace(request.ReferenceAnswer) ||
            request.ReferenceAnswer.Length > RetrievalItem.MaximumReferenceAnswerLength ||
            string.IsNullOrWhiteSpace(request.EvaluationRubric) ||
            request.EvaluationRubric.Length > RetrievalItem.MaximumEvaluationRubricLength)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["retrievalItem"] = ["Retrieval item fields are invalid."]
            });
        }

        var result = await service.UpdateAsync(
            itemId,
            request.Prompt,
            exerciseType,
            request.ReferenceAnswer,
            request.EvaluationRubric,
            cancellationToken);
        return ToMutationResult(result);
    }

    private static async Task<IResult> SetActiveAsync(
        Guid itemId,
        bool isActive,
        RetrievalItemManagementService service,
        CancellationToken cancellationToken)
    {
        var result = await service.SetActiveAsync(itemId, isActive, cancellationToken);
        return ToMutationResult(result);
    }

    private static IResult ToMutationResult(RetrievalItemMutationResult result) =>
        result switch
        {
            RetrievalItemMutationResult.Updated => TypedResults.NoContent(),
            RetrievalItemMutationResult.NotFound => TypedResults.NotFound(),
            RetrievalItemMutationResult.UnfinishedSessionConflict => TypedResults.Problem(
                "This retrieval item is in an unfinished review session. Complete the session before editing or changing its status.",
                statusCode: StatusCodes.Status409Conflict),
            RetrievalItemMutationResult.InvalidExerciseType => TypedResults.ValidationProblem(
                new Dictionary<string, string[]>
                {
                    ["exerciseType"] =
                    [
                        "The exercise type must match the item's relationship provenance."
                    ]
                }),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    private static async Task<IResult> GenerateAsync(
        Guid sourceId,
        RetrievalItemGenerationService service,
        ISchedulingStateRepository schedulingStateRepository,
        ICurrentUser currentUser,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);
        try
        {
            var generated = await service.GenerateAsync(sourceId, cancellationToken);
            if (generated is null)
            {
                return TypedResults.NotFound();
            }

            var schedules = await schedulingStateRepository.GetByRetrievalItemIdsAsync(
                generated.Select(item => item.Id).ToArray(),
                currentUser.Subject,
                cancellationToken);
            return TypedResults.Ok(generated
                .Select(item => ToResponse(item, schedules.GetValueOrDefault(item.Id)))
                .ToArray());
        }
        catch (NoApprovedRetrievalConceptsException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "RetrievalItemGeneration",
                "NoApprovedConcepts",
                StatusCodes.Status422UnprocessableEntity,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "The source has no approved concepts available for retrieval generation.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (RetrievalItemGenerationValidationException ex)
        {
            OperationalLogging.LogWorkflowValidationWarning(
                logger,
                "RetrievalItemGeneration",
                "ValidationFailed",
                ex.Reason.ToString(),
                StatusCodes.Status422UnprocessableEntity,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "The generator returned invalid or unsupported retrieval items.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (RetrievalItemGeneratorUnavailableException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "RetrievalItemGeneration",
                "ProviderUnavailable",
                StatusCodes.Status503ServiceUnavailable,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Retrieval item generation is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (ProviderConsentRequiredException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "RetrievalItemGeneration",
                "ConsentRequired",
                StatusCodes.Status428PreconditionRequired,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Review and accept the current AI provider disclosure before generating retrieval items.",
                statusCode: StatusCodes.Status428PreconditionRequired);
        }
        catch (RetrievalItemKnowledgeChangedException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "RetrievalItemGeneration",
                "KnowledgeChanged",
                StatusCodes.Status409Conflict,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Approved concepts changed during generation; retry the request.",
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (RetrievalItemProviderException ex)
        {
            OperationalLogging.LogWorkflowProviderError(
                logger,
                "RetrievalItemGeneration",
                "ProviderFailed",
                ex.Code,
                ex.ProviderStatusCode,
                ex.ProviderErrorType,
                ex.ProviderErrorCode,
                ex.ProviderErrorParam,
                StatusCodes.Status502BadGateway,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Retrieval generation could not be completed. Please try again.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> GetBySourceAsync(
        Guid sourceId,
        RetrievalItemGenerationService service,
        ISchedulingStateRepository schedulingStateRepository,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var items = await service.GetBySourceAsync(sourceId, cancellationToken);
        if (items is null)
        {
            return TypedResults.NotFound();
        }

        var schedules = await schedulingStateRepository.GetByRetrievalItemIdsAsync(
            items.Select(item => item.Id).ToArray(),
            currentUser.Subject,
            cancellationToken);
        return TypedResults.Ok(items
            .Select(item => ToResponse(item, schedules.GetValueOrDefault(item.Id)))
            .ToArray());
    }

    private static async Task<IResult> GetByIdAsync(
        Guid itemId,
        RetrievalItemGenerationService service,
        ISchedulingStateRepository schedulingStateRepository,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var item = await service.GetByIdAsync(itemId, cancellationToken);
        if (item is null)
        {
            return TypedResults.NotFound();
        }

        var schedules = await schedulingStateRepository.GetByRetrievalItemIdsAsync(
            [item.Id],
            currentUser.Subject,
            cancellationToken);
        return TypedResults.Ok(ToResponse(item, schedules.GetValueOrDefault(item.Id)));
    }

    private static RetrievalItemResponse ToResponse(RetrievalItem item, SchedulingState? schedule = null) =>
        new(
            item.Id,
            item.SourceId,
            item.Prompt,
            item.ExerciseType.ToString(),
            item.ReferenceAnswer,
            item.EvaluationRubric,
            item.ConceptLinks
                .OrderBy(link => link.ConceptId)
                .Select(link => new RetrievalItemConceptResponse(link.ConceptId, link.Evidence))
                .ToArray(),
            item.RelationshipId is Guid relationshipId && item.RelationshipEvidence is string evidence
                ? new RetrievalItemRelationshipResponse(relationshipId, evidence)
                : null,
            item.IsActive,
            item.CreatedAt,
            item.UpdatedAt,
            schedule is null
                ? null
                : new RetrievalItemScheduleResponse(
                    schedule.State.ToString(),
                    schedule.Due,
                    schedule.LastReview,
                    schedule.Stability,
                    schedule.Difficulty));
}
