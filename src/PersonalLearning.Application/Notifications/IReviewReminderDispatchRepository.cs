using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.Notifications;

public interface IReviewReminderDispatchRepository
{
    Task<bool> TryClaimDispatchAsync(ReviewReminderDispatch dispatch, CancellationToken cancellationToken);

    Task ReleaseClaimAsync(string userId, DateOnly dispatchDate, string channel, CancellationToken cancellationToken);
}
