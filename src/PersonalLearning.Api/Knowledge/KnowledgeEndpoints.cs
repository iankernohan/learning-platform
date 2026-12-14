using PersonalLearning.Api.Knowledge;
using PersonalLearning.Api.Operations;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Api.Knowledge;

public static class KnowledgeEndpoints
{
    public static RouteGroupBuilder MapKnowledge(this RouteGroupBuilder api)
    {
        var sources = api.MapGroup("/sources");
        sources.MapPost("/{sourceId:guid}/process", ProcessAsync)
            .Produces<KnowledgeGraphResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        sources.MapGet("/{sourceId:guid}/knowledge", GetSourceKnowledgeAsync)
            .Produces<KnowledgeGraphResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        var concepts = api.MapGroup("/knowledge/concepts");
        concepts.MapPatch("/{conceptId:guid}", CorrectConceptAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound);
        concepts.MapPost("/{conceptId:guid}/accept", (Guid conceptId, KnowledgeReviewService service, CancellationToken token) =>
            ReviewConceptAsync(conceptId, KnowledgeReviewAction.Accept, null, service, token))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
        concepts.MapPost("/{conceptId:guid}/reject", (Guid conceptId, KnowledgeReviewService service, CancellationToken token) =>
            ReviewConceptAsync(conceptId, KnowledgeReviewAction.Reject, null, service, token))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
        concepts.MapPost("/{conceptId:guid}/clarify", async (
            Guid conceptId,
            ClarifyKnowledgeRequest? request,
            KnowledgeReviewService service,
            CancellationToken token) =>
        {
            if (string.IsNullOrWhiteSpace(request?.Note) || request.Note.Length > 2_000)
            {
                return ValidationProblem("note", "A clarification note of at most 2,000 characters is required.");
            }

            return await ReviewConceptAsync(
                conceptId,
                KnowledgeReviewAction.Clarify,
                request.Note,
                service,
                token);
        })
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound);

        var relationships = api.MapGroup("/knowledge/relationships");
        relationships.MapPatch("/{relationshipId:guid}", CorrectRelationshipAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound);
        relationships.MapPost("/{relationshipId:guid}/accept", (Guid relationshipId, KnowledgeReviewService service, CancellationToken token) =>
            ReviewRelationshipAsync(relationshipId, KnowledgeReviewAction.Accept, null, service, token))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
        relationships.MapPost("/{relationshipId:guid}/reject", (Guid relationshipId, KnowledgeReviewService service, CancellationToken token) =>
            ReviewRelationshipAsync(relationshipId, KnowledgeReviewAction.Reject, null, service, token))
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
        relationships.MapPost("/{relationshipId:guid}/clarify", async (
            Guid relationshipId,
            ClarifyKnowledgeRequest? request,
            KnowledgeReviewService service,
            CancellationToken token) =>
        {
            if (string.IsNullOrWhiteSpace(request?.Note) || request.Note.Length > 2_000)
            {
                return ValidationProblem("note", "A clarification note of at most 2,000 characters is required.");
            }

            return await ReviewRelationshipAsync(
                relationshipId,
                KnowledgeReviewAction.Clarify,
                request.Note,
                service,
                token);
        })
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound);

        return api;
    }

    private static async Task<IResult> ProcessAsync(
        Guid sourceId,
        KnowledgeProcessingService service,
        HttpContext httpContext,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(OperationalLogging.CategoryName);
        try
        {
            var graph = await service.ProcessAsync(sourceId, cancellationToken);
            return graph is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(ToResponse(graph));
        }
        catch (KnowledgeExtractionValidationException exception)
        {
            OperationalLogging.LogWorkflowValidationWarning(
                logger,
                "KnowledgeProcessing",
                "ValidationFailed",
                exception.Reason.ToString(),
                StatusCodes.Status422UnprocessableEntity,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "The processor returned invalid or unsupported knowledge.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (KnowledgeProcessorUnavailableException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "KnowledgeProcessing",
                "ProviderUnavailable",
                StatusCodes.Status503ServiceUnavailable,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Knowledge processing is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (ProviderConsentRequiredException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "KnowledgeProcessing",
                "ConsentRequired",
                StatusCodes.Status428PreconditionRequired,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Review and accept the current AI provider disclosure before processing this source.",
                statusCode: StatusCodes.Status428PreconditionRequired);
        }
        catch (KnowledgeProcessingInProgressException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "KnowledgeProcessing",
                "AlreadyInProgress",
                StatusCodes.Status409Conflict,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Knowledge processing is already in progress.",
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (KnowledgeProcessingLeaseLostException)
        {
            OperationalLogging.LogWorkflowWarning(
                logger,
                "KnowledgeProcessing",
                "LeaseLost",
                StatusCodes.Status409Conflict,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "The knowledge processing attempt was superseded; retry the request.",
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (KnowledgeProcessingFailedException)
        {
            OperationalLogging.LogWorkflowError(
                logger,
                "KnowledgeProcessing",
                "ProviderFailed",
                StatusCodes.Status502BadGateway,
                httpContext.TraceIdentifier);
            return TypedResults.Problem(
                "Knowledge processing failed.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> GetSourceKnowledgeAsync(
        Guid sourceId,
        KnowledgeReviewService service,
        CancellationToken cancellationToken)
    {
        var graph = await service.GetBySourceAsync(sourceId, cancellationToken);
        return graph is null ? TypedResults.NotFound() : TypedResults.Ok(ToResponse(graph));
    }

    private static async Task<IResult> CorrectConceptAsync(
        Guid conceptId,
        CorrectKnowledgeConceptRequest? request,
        KnowledgeReviewService service,
        CancellationToken cancellationToken)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Name) ||
            request.Name.Length > 200 ||
            string.IsNullOrWhiteSpace(request.Definition) ||
            request.Definition.Length > 4_000 ||
            request.Explanation?.Length > 4_000 ||
            (request.ApplicationEvidence is not null &&
             (string.IsNullOrWhiteSpace(request.ApplicationEvidence) ||
              request.ApplicationEvidence.Length > KnowledgeConcept.MaxApplicationEvidenceLength)))
        {
            return ValidationProblem("concept", "Concept fields are invalid.");
        }

        try
        {
            var updated = await service.CorrectConceptAsync(
                conceptId,
                request.Name,
                request.Definition,
                request.Explanation,
                request.ApplicationEvidence,
                request.HasApplicationEvidence,
                cancellationToken);
            return updated ? TypedResults.NoContent() : TypedResults.NotFound();
        }
        catch (KnowledgeApplicationEvidenceValidationException)
        {
            return ValidationProblem(
                "applicationEvidence",
                "Application evidence must be an exact excerpt of the original source.");
        }
    }

    private static async Task<IResult> CorrectRelationshipAsync(
        Guid relationshipId,
        CorrectKnowledgeRelationshipRequest? request,
        KnowledgeReviewService service,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<KnowledgeRelationshipType>(request?.Type, true, out var type) ||
            !Enum.IsDefined(type))
        {
            return ValidationProblem("type", "The relationship type is not supported.");
        }

        var updated = await service.CorrectRelationshipAsync(relationshipId, type, cancellationToken);
        return updated ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<IResult> ReviewConceptAsync(
        Guid conceptId,
        KnowledgeReviewAction action,
        string? note,
        KnowledgeReviewService service,
        CancellationToken cancellationToken)
    {
        var updated = await service.ReviewConceptAsync(conceptId, action, note, cancellationToken);
        return updated ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static async Task<IResult> ReviewRelationshipAsync(
        Guid relationshipId,
        KnowledgeReviewAction action,
        string? note,
        KnowledgeReviewService service,
        CancellationToken cancellationToken)
    {
        var updated = await service.ReviewRelationshipAsync(relationshipId, action, note, cancellationToken);
        return updated ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static IResult ValidationProblem(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static KnowledgeGraphResponse ToResponse(KnowledgeGraph graph) =>
        new(
            graph.Concepts.Select(concept => new KnowledgeConceptResponse(
                concept.Id,
                concept.SourceId,
                concept.Name,
                concept.Definition,
                concept.Explanation,
                concept.Evidence,
                concept.ApplicationEvidence,
                concept.Confidence,
                concept.ReviewFlags.Select(flag => flag.ToString()).ToArray(),
                concept.ReviewStatus.ToString(),
                concept.CreatedAt,
                concept.UpdatedAt)).ToArray(),
            graph.Relationships.Select(relationship => new KnowledgeRelationshipResponse(
                relationship.Id,
                relationship.SourceId,
                relationship.FromConceptId,
                relationship.ToConceptId,
                relationship.Type.ToString(),
                relationship.Evidence,
                relationship.Confidence,
                relationship.ReviewFlags.Select(flag => flag.ToString()).ToArray(),
                relationship.ReviewStatus.ToString(),
                relationship.CreatedAt,
                relationship.UpdatedAt)).ToArray(),
            graph.ReviewHistory.Select(reviewEvent => new KnowledgeReviewEventResponse(
                reviewEvent.Id,
                reviewEvent.ConceptId,
                reviewEvent.RelationshipId,
                reviewEvent.Action.ToString(),
                reviewEvent.Actor.ToString(),
                reviewEvent.OldValue,
                reviewEvent.NewValue,
                reviewEvent.Note,
                reviewEvent.UserId,
                reviewEvent.CreatedAt)).ToArray());
}
