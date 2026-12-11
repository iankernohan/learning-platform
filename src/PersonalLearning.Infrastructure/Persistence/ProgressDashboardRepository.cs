using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.Dashboard;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ProgressDashboardRepository(LearningDbContext dbContext) : IProgressDashboardRepository
{
    private const string AgainRating = "Again";
    private const string NewCardState = nameof(SchedulingCardState.New);

    public async Task<ProgressCounts> GetCountsAsync(
        string userId,
        DateTimeOffset now,
        DateTimeOffset startOfUtcDay,
        CancellationToken cancellationToken)
    {
        var sourceCount = await dbContext.LearningSources
            .AsNoTracking()
            .CountAsync(source => source.UserId == userId, cancellationToken);
        var concepts = await dbContext.KnowledgeConcepts
            .AsNoTracking()
            .Where(concept => concept.UserId == userId && concept.ReviewStatus != KnowledgeReviewStatus.Rejected)
            .GroupBy(concept => concept.ReviewStatus)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToArrayAsync(cancellationToken);
        var activeItems = dbContext.RetrievalItems
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.IsActive);
        var activeItemCount = await activeItems.CountAsync(cancellationToken);
        var schedule = activeItems.Join(
            dbContext.RetrievalItemSchedulingStates.AsNoTracking(),
            item => item.Id,
            state => state.RetrievalItemId,
            (_, state) => new { state.State, state.Due });
        var dueCount = await schedule.CountAsync(entry => entry.Due <= now, cancellationToken);
        var overdueCount = await schedule.CountAsync(
            entry => entry.State != NewCardState && entry.Due < startOfUtcDay,
            cancellationToken);

        return new ProgressCounts(
            sourceCount,
            concepts.Sum(concept => concept.Count),
            concepts.Where(concept => concept.Status == KnowledgeReviewStatus.Accepted).Sum(concept => concept.Count),
            concepts.Where(concept => concept.Status != KnowledgeReviewStatus.Accepted).Sum(concept => concept.Count),
            activeItemCount,
            dueCount,
            overdueCount);
    }

    public async Task<IReadOnlyList<ReviewEvaluationSample>> GetReviewEvaluationsAsync(
        string userId,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.Database
            .SqlQuery<EvaluationRow>(
                $"""
                SELECT "ReviewedAt" AS "ReviewedAt",
                       ("EvaluationJson"::jsonb ->> 'correctness') AS "Correctness"
                FROM review_logs
                WHERE "UserId" = {userId}
                  AND "ReviewedAt" >= {from}
                  AND "ReviewedAt" <= {until}
                """)
            .ToArrayAsync(cancellationToken);
        return rows
            .Select(row => new ReviewEvaluationSample(
                row.ReviewedAt,
                Enum.TryParse<AnswerCorrectness>(row.Correctness, ignoreCase: true, out var correctness) &&
                Enum.IsDefined(correctness)
                    ? correctness
                    : null))
            .ToArray();
    }

    public async Task<IReadOnlyList<MissedConcept>> GetMissedConceptsAsync(
        string userId,
        DateTimeOffset from,
        DateTimeOffset until,
        int limit,
        CancellationToken cancellationToken)
    {
        var againLogs = dbContext.ReviewLogs
            .AsNoTracking()
            .Where(log => log.UserId == userId &&
                log.ConfirmedRating == AgainRating &&
                log.ReviewedAt >= from &&
                log.ReviewedAt <= until);
        var rows = await (
                from log in againLogs
                join link in dbContext.RetrievalItemConcepts.AsNoTracking()
                    on log.RetrievalItemId equals link.RetrievalItemId
                join concept in dbContext.KnowledgeConcepts.AsNoTracking()
                    on link.ConceptId equals concept.Id
                where concept.UserId == userId && concept.ReviewStatus != KnowledgeReviewStatus.Rejected
                group log by new { concept.Id, concept.Name } into grouped
                orderby grouped.Count() descending, grouped.Key.Name, grouped.Key.Id
                select new { grouped.Key.Id, grouped.Key.Name, Count = grouped.Count() })
            .Take(limit)
            .ToArrayAsync(cancellationToken);
        return rows.Select(row => new MissedConcept(row.Id, row.Name, row.Count)).ToArray();
    }

    public async Task<UpcomingScheduleData> GetUpcomingScheduleDataAsync(
        string userId,
        DateTimeOffset now,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        var futureSchedule = dbContext.RetrievalItems
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.IsActive)
            .Join(
                dbContext.RetrievalItemSchedulingStates.AsNoTracking(),
                item => item.Id,
                state => state.RetrievalItemId,
                (_, state) => state.Due)
            .Where(due => due > now);

        var nextDueAt = await futureSchedule
            .Select(due => (DateTimeOffset?)due)
            .MinAsync(cancellationToken);

        var withinWindow = await futureSchedule
            .Where(due => due <= until)
            .ToArrayAsync(cancellationToken);

        return new UpcomingScheduleData(nextDueAt?.ToUniversalTime(), withinWindow);
    }

    private sealed record EvaluationRow(DateTimeOffset ReviewedAt, string? Correctness);
}
