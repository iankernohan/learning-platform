using PersonalLearning.Application.Identity;

namespace PersonalLearning.Api.Identity;

internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string Subject =>
        httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value
        ?? throw new InvalidOperationException("The authenticated user has no subject.");
}
