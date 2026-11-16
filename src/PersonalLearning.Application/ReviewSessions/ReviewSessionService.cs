using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewSessions;

public sealed class ReviewSessionService(
    ICurrentUser currentUser,
    IReviewSessionRepository repository,
    ReviewSelectionPolicy selectionPolicy)
{
    public Task<ReviewSession?> StartOrResumeDailyAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        repository.StartOrResumeAsync(
            currentUser.Subject,
            now,
            context => selectionPolicy.Select(context, now),
            cancellationToken);

    public Task<ReviewSession?> GetAsync(Guid sessionId, CancellationToken cancellationToken) =>
        repository.GetByIdAndUserAsync(sessionId, currentUser.Subject, cancellationToken);
}
