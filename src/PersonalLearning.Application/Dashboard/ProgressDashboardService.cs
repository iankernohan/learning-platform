using PersonalLearning.Application.Identity;
using PersonalLearning.Application.ReviewSessions;

namespace PersonalLearning.Application.Dashboard;

public sealed class ProgressDashboardService(
    ICurrentUser currentUser,
    IProgressDashboardRepository repository)
{
    public const int AccuracyWeekCount = 4;
    public const int MissedConceptWindowDays = 30;
    public const int MaximumMissedConcepts = 5;
    public const int UpcomingForecastDayCount = 7;
    public const int UpcomingWindowDays = 30;

    public async Task<ProgressDashboard> GetAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var userId = currentUser.Subject;
        var utcNow = now.ToUniversalTime();
        var startOfDay = new DateTimeOffset(utcNow.UtcDateTime.Date, TimeSpan.Zero);
        var currentWeekStart = WeekStart(DateOnly.FromDateTime(utcNow.UtcDateTime));
        var firstWeekStart = currentWeekStart.AddDays(-7 * (AccuracyWeekCount - 1));

        var counts = await repository.GetCountsAsync(userId, utcNow, startOfDay, cancellationToken);
        var samples = await repository.GetReviewEvaluationsAsync(
            userId,
            ToUtcStart(firstWeekStart),
            utcNow,
            cancellationToken);
        var missed = await repository.GetMissedConceptsAsync(
            userId,
            utcNow.AddDays(-MissedConceptWindowDays),
            utcNow,
            MaximumMissedConcepts,
            cancellationToken);
        var upcomingData = await repository.GetUpcomingScheduleDataAsync(
            userId,
            utcNow,
            utcNow.AddDays(UpcomingWindowDays),
            cancellationToken);

        return new ProgressDashboard(
            counts,
            BuildWeeklyAccuracy(samples, firstWeekStart, utcNow),
            RankMissedConcepts(missed),
            BuildUpcomingSchedule(upcomingData, utcNow));
    }

    public static UpcomingSchedule BuildUpcomingSchedule(
        UpcomingScheduleData data,
        DateTimeOffset now)
    {
        var utcNow = now.ToUniversalTime();
        var within24HoursEnd = utcNow.AddHours(24);
        var within7DaysEnd = utcNow.AddDays(7);
        var within30DaysEnd = utcNow.AddDays(UpcomingWindowDays);

        var futureDues = data.FutureDueWithin30Days
            .Select(due => due.ToUniversalTime())
            .Where(due => due > utcNow)
            .ToArray();

        var dueWithin24HoursCount = futureDues.Count(due => due <= within24HoursEnd);
        var dueWithin7DaysCount = futureDues.Count(due => due <= within7DaysEnd);
        var dueWithin30DaysCount = futureDues.Count(due => due <= within30DaysEnd);

        var todayUtc = DateOnly.FromDateTime(utcNow.UtcDateTime);
        var dailyCounts = futureDues
            .GroupBy(due => DateOnly.FromDateTime(due.UtcDateTime))
            .ToDictionary(group => group.Key, group => group.Count());

        var dailyForecast = Enumerable.Range(0, UpcomingForecastDayCount)
            .Select(offset =>
            {
                var date = todayUtc.AddDays(offset);
                return new UpcomingDayForecast(date, dailyCounts.GetValueOrDefault(date, 0));
            })
            .ToArray();

        var nextDueAt = data.NextDueAt is { } earliest && earliest.ToUniversalTime() > utcNow
            ? earliest.ToUniversalTime()
            : (futureDues.Length > 0 ? futureDues.Min() : (DateTimeOffset?)null);

        return new UpcomingSchedule(
            nextDueAt,
            dueWithin24HoursCount,
            dueWithin7DaysCount,
            dueWithin30DaysCount,
            dailyForecast);
    }

    public static IReadOnlyList<WeeklyAccuracy> BuildWeeklyAccuracy(
        IEnumerable<ReviewEvaluationSample> samples,
        DateOnly firstWeekStart,
        DateTimeOffset now)
    {
        var windowStart = ToUtcStart(firstWeekStart);
        var windowEnd = now.ToUniversalTime();
        var inWindow = samples
            .Where(sample => sample.ReviewedAt >= windowStart && sample.ReviewedAt <= windowEnd)
            .ToArray();

        return Enumerable.Range(0, AccuracyWeekCount)
            .Select(index =>
            {
                var weekStart = firstWeekStart.AddDays(7 * index);
                var start = ToUtcStart(weekStart);
                var end = start.AddDays(7);
                var week = inWindow.Where(sample => sample.ReviewedAt >= start && sample.ReviewedAt < end).ToArray();
                var evaluated = week.Where(sample => sample.Correctness is not null).ToArray();
                return new WeeklyAccuracy(
                    weekStart,
                    week.Length,
                    evaluated.Length,
                    evaluated.Count(sample => sample.Correctness == AnswerCorrectness.Correct));
            })
            .ToArray();
    }

    public static IReadOnlyList<MissedConcept> RankMissedConcepts(IEnumerable<MissedConcept> concepts) =>
        concepts
            .Where(concept => concept.AgainCount > 0)
            .OrderByDescending(concept => concept.AgainCount)
            .ThenBy(concept => concept.Name, StringComparer.Ordinal)
            .ThenBy(concept => concept.ConceptId)
            .Take(MaximumMissedConcepts)
            .ToArray();

    public static DateOnly WeekStart(DateOnly date) =>
        date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static DateTimeOffset ToUtcStart(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
