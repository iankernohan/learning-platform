using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewPreferences;

public interface IReviewPreferencesRepository
{
    Task<ReviewPreferencesRecord?> GetAsync(string userId, CancellationToken cancellationToken);

    Task UpsertAsync(ReviewPreferencesRecord preferences, CancellationToken cancellationToken);
}
