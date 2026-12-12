using PersonalLearning.Application.ReviewSessions;

namespace PersonalLearning.Application.Dashboard;

public sealed record ProgressCounts(
    int SourceCount,
    int ConceptCount,
    int AcceptedConceptCount,
    int NeedsReviewConceptCount,
    int ActiveRetrievalItemCount,
    int DueCount,
    int OverdueCount);

public sealed record ReviewEvaluationSample(DateTimeOffset ReviewedAt, AnswerCorrectness? Correctness);

public sealed record MissedConcept(Guid ConceptId, string Name, int AgainCount);

public sealed record WeeklyAccuracy(
    DateOnly WeekStart,
    int ReviewedCount,
    int EvaluatedCount,
    int CorrectCount)
{
    public double? Accuracy => EvaluatedCount == 0 ? null : (double)CorrectCount / EvaluatedCount;
}

public sealed record UpcomingDayForecast(DateOnly Date, int Count);

public sealed record UpcomingSchedule(
    DateTimeOffset? NextDueAt,
    int DueWithin24HoursCount,
    int DueWithin7DaysCount,
    int DueWithin30DaysCount,
    IReadOnlyList<UpcomingDayForecast> DailyForecast);

public sealed record UpcomingScheduleData(
    DateTimeOffset? NextDueAt,
    IReadOnlyList<DateTimeOffset> FutureDueWithin30Days);

public sealed record ProgressDashboard(
    ProgressCounts Counts,
    IReadOnlyList<WeeklyAccuracy> WeeklyAccuracy,
    IReadOnlyList<MissedConcept> MissedConcepts,
    UpcomingSchedule UpcomingSchedule);

public interface IProgressDashboardRepository
{
    Task<ProgressCounts> GetCountsAsync(
        string userId,
        DateTimeOffset now,
        DateTimeOffset startOfUtcDay,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ReviewEvaluationSample>> GetReviewEvaluationsAsync(
        string userId,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<MissedConcept>> GetMissedConceptsAsync(
        string userId,
        DateTimeOffset from,
        DateTimeOffset until,
        int limit,
        CancellationToken cancellationToken);

    Task<UpcomingScheduleData> GetUpcomingScheduleDataAsync(
        string userId,
        DateTimeOffset now,
        DateTimeOffset until,
        CancellationToken cancellationToken);
}
