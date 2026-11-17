using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Api.RetrievalItems;

public static class RetrievalItemEndpoints
{
    public static RouteGroupBuilder MapRetrievalItems(this RouteGroupBuilder api)
    {
        var sources = api.MapGroup("/sources");
        sources.MapPost("/{sourceId:guid}/retrieval-items", GenerateAsync);
        sources.MapGet("/{sourceId:guid}/retrieval-items", GetBySourceAsync);

        var items = api.MapGroup("/retrieval-items");
        items.MapGet("/{itemId:guid}", GetByIdAsync);
        return api;
    }

    private static async Task<IResult> GenerateAsync(
        Guid sourceId,
        RetrievalItemGenerationService service,
        CancellationToken cancellationToken)
    {
        try
        {
            var generated = await service.GenerateAsync(sourceId, cancellationToken);
            return generated is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(generated.Select(ToResponse).ToArray());
        }
        catch (NoApprovedRetrievalConceptsException)
        {
            return TypedResults.Problem(
                "The source has no approved concepts available for retrieval generation.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (RetrievalItemGenerationValidationException)
        {
            return TypedResults.Problem(
                "The generator returned invalid or unsupported retrieval items.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (RetrievalItemGeneratorUnavailableException)
        {
            return TypedResults.Problem(
                "Retrieval item generation is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (RetrievalItemKnowledgeChangedException)
        {
            return TypedResults.Problem(
                "Approved concepts changed during generation; retry the request.",
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (RetrievalItemProviderException)
        {
            return TypedResults.Problem(
                "Retrieval generation could not be completed. Please try again.",
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> GetBySourceAsync(
        Guid sourceId,
        RetrievalItemGenerationService service,
        CancellationToken cancellationToken)
    {
        var items = await service.GetBySourceAsync(sourceId, cancellationToken);
        return items is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(items.Select(ToResponse).ToArray());
    }

    private static async Task<IResult> GetByIdAsync(
        Guid itemId,
        RetrievalItemGenerationService service,
        CancellationToken cancellationToken)
    {
        var item = await service.GetByIdAsync(itemId, cancellationToken);
        return item is null ? TypedResults.NotFound() : TypedResults.Ok(ToResponse(item));
    }

    private static RetrievalItemResponse ToResponse(RetrievalItem item) =>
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
            item.UpdatedAt);
}
