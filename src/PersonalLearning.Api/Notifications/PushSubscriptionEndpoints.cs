using PersonalLearning.Application.Notifications;

namespace PersonalLearning.Api.Notifications;

public static class PushSubscriptionEndpoints
{
    public static RouteGroupBuilder MapPushSubscriptions(this RouteGroupBuilder api)
    {
        var subscriptions = api.MapGroup("/push-subscriptions");
        subscriptions.MapGet("/config", GetConfig)
            .Produces<PushSubscriptionConfigResponse>(StatusCodes.Status200OK);
        subscriptions.MapGet("", ListAsync)
            .Produces<PushSubscriptionCollectionResponse>(StatusCodes.Status200OK);
        subscriptions.MapPut("", UpsertAsync)
            .Produces<PushSubscriptionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status409Conflict);
        subscriptions.MapDelete("/{id:guid}", DeleteAsync)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
        return api;
    }

    private static IResult GetConfig(PushSubscriptionService service)
    {
        var config = service.GetClientConfig();
        return TypedResults.Ok(new PushSubscriptionConfigResponse(config.Enabled, config.VapidPublicKey));
    }

    private static async Task<IResult> ListAsync(
        PushSubscriptionService service,
        CancellationToken cancellationToken)
    {
        var items = await service.ListAsync(cancellationToken);
        return TypedResults.Ok(new PushSubscriptionCollectionResponse(
            items.Select(ToResponse).ToArray()));
    }

    private static async Task<IResult> UpsertAsync(
        UpsertPushSubscriptionRequest? request,
        PushSubscriptionService service,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return TypedResults.BadRequest(new { message = "A push subscription payload is required." });
        }

        try
        {
            var summary = await service.UpsertAsync(
                request.Endpoint,
                request.P256dh,
                request.Auth,
                request.DeviceLabel,
                cancellationToken);
            return TypedResults.Ok(ToResponse(summary));
        }
        catch (InvalidPushSubscriptionException exception)
        {
            return TypedResults.BadRequest(new { message = exception.Message });
        }
        catch (PushSubscriptionLimitExceededException exception)
        {
            return TypedResults.Conflict(new { message = exception.Message });
        }
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        PushSubscriptionService service,
        CancellationToken cancellationToken)
    {
        var deleted = await service.DeleteAsync(id, cancellationToken);
        return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static PushSubscriptionResponse ToResponse(PushSubscriptionSummary summary) =>
        new(
            summary.Id,
            summary.EndpointHost,
            summary.DeviceLabel,
            summary.CreatedAt,
            summary.LastUsedAt);
}

public sealed record PushSubscriptionConfigResponse(
    bool Enabled,
    string? VapidPublicKey);

public sealed record UpsertPushSubscriptionRequest(
    string Endpoint,
    string P256dh,
    string Auth,
    string? DeviceLabel = null);

public sealed record PushSubscriptionResponse(
    Guid Id,
    string EndpointHost,
    string? DeviceLabel,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt);

public sealed record PushSubscriptionCollectionResponse(
    IReadOnlyList<PushSubscriptionResponse> Items);
