using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewPreferences;

public sealed class ReviewPreferencesService(
    ICurrentUser currentUser,
    IReviewPreferencesRepository repository,
    double defaultDesiredRetention = ReviewPreferencesRecord.DefaultDesiredRetention)
{
    public const int MinimumTargetDurationMinutes = 1;
    public const int MaximumTargetDurationMinutes = 120;
    public const int MinimumDueItemsPerSession = 1;
    public const int MaximumDueItemsPerSession = 100;
    public const int MinimumNewItemsPerUtcDay = 0;
    public const int MaximumNewItemsPerUtcDay = 50;
    public const double MinimumDesiredRetention = 0.7;
    public const double MaximumDesiredRetention = 0.99;

    private readonly double _defaultDesiredRetention = ValidateDefaultDesiredRetention(defaultDesiredRetention);

    public async Task<ReviewPreferencesRecord> GetAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.Subject;
        return await repository.GetAsync(userId, cancellationToken)
            ?? new ReviewPreferencesRecord(userId, desiredRetention: _defaultDesiredRetention);
    }

    public async Task<ReviewPreferencesRecord> UpdateAsync(
        int targetDurationMinutes,
        int maximumDueItemsPerSession,
        int maximumNewItemsPerUtcDay,
        double desiredRetention,
        CancellationToken cancellationToken)
    {
        if (targetDurationMinutes is < MinimumTargetDurationMinutes or > MaximumTargetDurationMinutes ||
            maximumDueItemsPerSession is < MinimumDueItemsPerSession or > MaximumDueItemsPerSession ||
            maximumNewItemsPerUtcDay is < MinimumNewItemsPerUtcDay or > MaximumNewItemsPerUtcDay ||
            !double.IsFinite(desiredRetention) ||
            desiredRetention is < MinimumDesiredRetention or > MaximumDesiredRetention)
        {
            throw new InvalidReviewPreferencesException();
        }

        var preferences = new ReviewPreferencesRecord(
            currentUser.Subject,
            targetDurationMinutes,
            maximumDueItemsPerSession,
            maximumNewItemsPerUtcDay,
            desiredRetention);
        await repository.UpsertAsync(preferences, cancellationToken);
        return preferences;
    }

    private static double ValidateDefaultDesiredRetention(double desiredRetention)
    {
        if (!double.IsFinite(desiredRetention) || desiredRetention is <= 0 or >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredRetention));
        }

        return desiredRetention;
    }
}

public sealed class InvalidReviewPreferencesException() : Exception(
    "Review preferences are outside the supported ranges.");
