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
        ArgumentNullException.ThrowIfNull(dispatch);

        var lockKey = $"{dispatch.UserId}:{dispatch.Channel}";
        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
            cancellationToken);

        var affectedRows = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO review_reminder_dispatches
                ("Id", "UserId", "DispatchDate", "Channel", "DueCount", "OverdueCount", "TopicCount", "DispatchedAt", "LatestDueAtNotified")
            SELECT
                {dispatch.Id}, {dispatch.UserId}, {dispatch.DispatchDate}, {dispatch.Channel}, {dispatch.DueCount}, {dispatch.OverdueCount}, {dispatch.TopicCount}, {dispatch.DispatchedAt}, {dispatch.LatestDueAtNotified}
            WHERE NOT EXISTS (
                SELECT 1
                FROM review_reminder_dispatches existing
                WHERE existing."UserId" = {dispatch.UserId}
                  AND existing."DispatchDate" = {dispatch.DispatchDate}
                  AND existing."Channel" = {dispatch.Channel}
                  AND existing."LatestDueAtNotified" >= {dispatch.LatestDueAtNotified}
            )
            ON CONFLICT ("UserId", "DispatchDate", "Channel", "LatestDueAtNotified") DO NOTHING
            """,
            cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return affectedRows == 1;
    }

    public async Task ReleaseClaimAsync(
        Guid dispatchId,
        string userId,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM review_reminder_dispatches
            WHERE "Id" = {dispatchId} AND "UserId" = {userId}
            """,
            cancellationToken);
    }
}
