using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewSessions;

public interface IReviewSessionRepository
{
    Task<ReviewSession?> StartOrResumeAsync(
        string userId,
        DateTimeOffset now,
        Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems,
        CancellationToken cancellationToken);

    Task<ReviewSession?> GetByIdAndUserAsync(
        Guid sessionId,
        string userId,
        CancellationToken cancellationToken);
}
