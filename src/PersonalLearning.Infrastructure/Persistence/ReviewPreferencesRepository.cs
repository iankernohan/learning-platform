using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewPreferencesRepository(LearningDbContext dbContext) : IReviewPreferencesRepository
{
    public Task<ReviewPreferencesRecord?> GetAsync(string userId, CancellationToken cancellationToken) =>
        dbContext.Set<ReviewPreferencesRecord>()
            .AsNoTracking()
            .SingleOrDefaultAsync(preferences => preferences.UserId == userId, cancellationToken);

    public async Task UpsertAsync(ReviewPreferencesRecord preferences, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO review_preferences
                ("UserId", "TargetDurationMinutes", "MaximumDueItemsPerSession", "MaximumNewItemsPerUtcDay", "DesiredRetention", "EmailRemindersEnabled", "ReminderEmail", "ReminderTimeZone", "ReminderHourLocal", "PushRemindersEnabled")
            VALUES
                ({preferences.UserId}, {preferences.TargetDurationMinutes}, {preferences.MaximumDueItemsPerSession}, {preferences.MaximumNewItemsPerUtcDay}, {preferences.DesiredRetention}, {preferences.EmailRemindersEnabled}, {preferences.ReminderEmail}, {preferences.ReminderTimeZone}, {preferences.ReminderHourLocal}, {preferences.PushRemindersEnabled})
            ON CONFLICT ("UserId") DO UPDATE SET
                "TargetDurationMinutes" = EXCLUDED."TargetDurationMinutes",
                "MaximumDueItemsPerSession" = EXCLUDED."MaximumDueItemsPerSession",
                "MaximumNewItemsPerUtcDay" = EXCLUDED."MaximumNewItemsPerUtcDay",
                "DesiredRetention" = EXCLUDED."DesiredRetention",
                "EmailRemindersEnabled" = EXCLUDED."EmailRemindersEnabled",
                "ReminderEmail" = EXCLUDED."ReminderEmail",
                "ReminderTimeZone" = EXCLUDED."ReminderTimeZone",
                "ReminderHourLocal" = EXCLUDED."ReminderHourLocal",
                "PushRemindersEnabled" = EXCLUDED."PushRemindersEnabled"
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ReviewPreferencesRecord>> GetOptedInPreferencesAsync(
        CancellationToken cancellationToken) =>
        await dbContext.Set<ReviewPreferencesRecord>()
            .AsNoTracking()
            .Where(preferences =>
                (preferences.EmailRemindersEnabled && preferences.ReminderEmail != null) ||
                preferences.PushRemindersEnabled)
            .OrderBy(preferences => preferences.UserId)
            .ToArrayAsync(cancellationToken);
}
