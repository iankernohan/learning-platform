using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.Notifications;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewReminderDispatchRepository(LearningDbContext dbContext)
    : IReviewReminderDispatchRepository
{
    public async Task<bool> TryClaimDispatchAsync(
        ReviewReminderDispatch dispatch,
        CancellationToken cancellationToken)
    {
        var affectedRows = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO review_reminder_dispatches
                ("Id", "UserId", "DispatchDate", "DueCount", "OverdueCount", "TopicCount", "DispatchedAt")
            VALUES
                ({dispatch.Id}, {dispatch.UserId}, {dispatch.DispatchDate}, {dispatch.DueCount}, {dispatch.OverdueCount}, {dispatch.TopicCount}, {dispatch.DispatchedAt})
            ON CONFLICT ("UserId", "DispatchDate") DO NOTHING
            """,
            cancellationToken);

        return affectedRows == 1;
    }

    public async Task ReleaseClaimAsync(
        string userId,
        DateOnly dispatchDate,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM review_reminder_dispatches
            WHERE "UserId" = {userId} AND "DispatchDate" = {dispatchDate}
            """,
            cancellationToken);
    }
}
