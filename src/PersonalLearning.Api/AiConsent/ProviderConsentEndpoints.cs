using PersonalLearning.Application.AiConsent;

namespace PersonalLearning.Api.AiConsent;

public static class ProviderConsentEndpoints
{
    public static RouteGroupBuilder MapProviderConsent(this RouteGroupBuilder api)
    {
        var consent = api.MapGroup("/provider-consent");
        consent.MapGet("", GetAsync)
            .Produces<ProviderConsentResponse>(StatusCodes.Status200OK);
        consent.MapPost("", GrantAsync)
            .Produces<ProviderConsentResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);
        consent.MapDelete("", WithdrawAsync)
            .Produces(StatusCodes.Status204NoContent);
        return api;
    }

    private static async Task<IResult> GetAsync(
        ProviderConsentService service,
        CancellationToken cancellationToken)
    {
        var status = await service.GetAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(status));
    }

    private static async Task<IResult> GrantAsync(
        GrantProviderConsentRequest? request,
        ProviderConsentService service,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return TypedResults.BadRequest(new { message = "Explicit acceptance of the current disclosure is required." });
        }

        try
        {
            await service.GrantAsync(
                request.Accepted,
                request.DisclosureVersion,
                cancellationToken);
            return TypedResults.Ok(ToResponse(await service.GetAsync(cancellationToken)));
        }
        catch (InvalidProviderConsentException)
        {
            return TypedResults.BadRequest(new
            {
                message = "Explicit acceptance of the current AI provider disclosure is required."
            });
        }
    }

    private static async Task<IResult> WithdrawAsync(
        ProviderConsentService service,
        CancellationToken cancellationToken)
    {
        await service.WithdrawAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static ProviderConsentResponse ToResponse(ProviderConsentStatus status) =>
        new(
            status.IsGranted,
            status.DisclosureVersion,
            status.GrantedAt,
            status.WithdrawnAt);
}

public sealed record GrantProviderConsentRequest(bool Accepted, string DisclosureVersion);

public sealed record ProviderConsentResponse(
    bool IsGranted,
    string DisclosureVersion,
    DateTimeOffset? GrantedAt,
    DateTimeOffset? WithdrawnAt);
