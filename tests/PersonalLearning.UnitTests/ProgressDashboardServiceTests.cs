using PersonalLearning.Application.Dashboard;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.ReviewSessions;

public sealed class ProgressDashboardServiceTests
{
    // Wednesday 2026-11-18; the current UTC calendar week starts Monday 2026-11-16.
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EmptyAccountReturnsFourWeeksWithoutFabricatedAccuracy()
    {
        var repository = new FakeRepository();
        var service = new ProgressDashboardService(new FakeCurrentUser("owner"), repository);

        var dashboard = await service.GetAsync(Now, CancellationToken.None);

        Assert.Equal(4, dashboard.WeeklyAccuracy.Count);
        Assert.Equal(
            [new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 16)],
            dashboard.WeeklyAccuracy.Select(week => week.WeekStart));
        Assert.All(dashboard.WeeklyAccuracy, week =>
        {
            Assert.Equal(0, week.ReviewedCount);
            Assert.Equal(0, week.EvaluatedCount);
            Assert.Null(week.Accuracy);
        });
        Assert.Empty(dashboard.MissedConcepts);
        Assert.Null(dashboard.UpcomingSchedule.NextDueAt);
        Assert.Equal(0, dashboard.UpcomingSchedule.DueWithin24HoursCount);
        Assert.Equal(0, dashboard.UpcomingSchedule.DueWithin7DaysCount);
        Assert.Equal(0, dashboard.UpcomingSchedule.DueWithin30DaysCount);
        Assert.Equal(7, dashboard.UpcomingSchedule.DailyForecast.Count);
        Assert.Equal(
            new DateOnly(2026, 11, 18),
            dashboard.UpcomingSchedule.DailyForecast[0].Date);
        Assert.All(dashboard.UpcomingSchedule.DailyForecast, day => Assert.Equal(0, day.Count));
        Assert.Equal("owner", repository.UserId);
        Assert.Equal(Now.AddDays(-30), repository.MissedFrom);
        Assert.Equal(new DateTimeOffset(2026, 10, 26, 0, 0, 0, TimeSpan.Zero), repository.EvaluationsFrom);
        Assert.Equal(new DateTimeOffset(2026, 11, 18, 0, 0, 0, TimeSpan.Zero), repository.StartOfUtcDay);
    }

    [Fact]
    public void WeekBoundariesAreUtcMondayBasedAndExcludeOlderAndFutureReviews()
    {
        var firstWeek = new DateOnly(2026, 10, 26);
        var samples = new[]
        {
            Sample(2026, 10, 25, 23, 59, AnswerCorrectness.Correct),
            Sample(2026, 10, 26, 0, 0, AnswerCorrectness.Correct),
            Sample(2026, 11, 1, 23, 59, AnswerCorrectness.Incorrect),
            Sample(2026, 11, 2, 0, 0, AnswerCorrectness.PartiallyCorrect),
            Sample(2026, 11, 18, 11, 0, AnswerCorrectness.Correct),
            Sample(2026, 11, 18, 11, 30, null),
            Sample(2026, 11, 18, 12, 1, AnswerCorrectness.Correct)
        };

        var weeks = ProgressDashboardService.BuildWeeklyAccuracy(samples, firstWeek, Now);

        Assert.Equal((2, 2, 1), Counts(weeks[0]));
        Assert.Equal(0.5, weeks[0].Accuracy);
        Assert.Equal((1, 1, 0), Counts(weeks[1]));
        Assert.Equal(0.0, weeks[1].Accuracy);
        Assert.Equal((0, 0, 0), Counts(weeks[2]));
        Assert.Null(weeks[2].Accuracy);
        Assert.Equal((2, 1, 1), Counts(weeks[3]));
        Assert.Equal(1.0, weeks[3].Accuracy);
    }

    [Fact]
    public void MissedConceptsAreRankedByCountThenNameThenIdAndLimitedToFive()
    {
        var low = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var high = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var concepts = new[]
        {
            new MissedConcept(high, "Beta", 2),
            new MissedConcept(low, "Beta", 2),
            new MissedConcept(Guid.NewGuid(), "Alpha", 2),
            new MissedConcept(Guid.NewGuid(), "Top", 9),
            new MissedConcept(Guid.NewGuid(), "Zero", 0),
            new MissedConcept(Guid.NewGuid(), "C", 1),
            new MissedConcept(Guid.NewGuid(), "D", 1),
            new MissedConcept(Guid.NewGuid(), "E", 1)
        };

        var ranked = ProgressDashboardService.RankMissedConcepts(concepts);

        Assert.Equal(["Top", "Alpha", "Beta", "Beta", "C"], ranked.Select(concept => concept.Name));
        Assert.Equal([low, high], ranked.Where(concept => concept.Name == "Beta").Select(concept => concept.ConceptId));
    }

    [Fact]
    public void BuildUpcomingScheduleComputesWindowsAndSevenUtcDayBuckets()
    {
        var data = new UpcomingScheduleData(
            Now.AddHours(6),
            [
                Now.AddMinutes(-5), // already due, must be excluded
                Now,                // due right now, must be excluded
                Now.AddHours(6),    // today (2026-11-18), within 24h/7d/30d
                Now.AddHours(24),   // tomorrow (2026-11-19), within 24h/7d/30d
                Now.AddDays(3),     // 2026-11-21, within 7d/30d
                Now.AddDays(7),     // 2026-11-25, within 7d/30d (outside 7-day bucket window 18..24)
                Now.AddDays(20)     // 2026-12-08, within 30d
            ]);

        var upcoming = ProgressDashboardService.BuildUpcomingSchedule(data, Now);

        Assert.Equal(Now.AddHours(6), upcoming.NextDueAt);
        Assert.Equal(2, upcoming.DueWithin24HoursCount);
        Assert.Equal(4, upcoming.DueWithin7DaysCount);
        Assert.Equal(5, upcoming.DueWithin30DaysCount);
        Assert.Equal(7, upcoming.DailyForecast.Count);
        Assert.Equal(
            [
                new UpcomingDayForecast(new DateOnly(2026, 11, 18), 1),
                new UpcomingDayForecast(new DateOnly(2026, 11, 19), 1),
                new UpcomingDayForecast(new DateOnly(2026, 11, 20), 0),
                new UpcomingDayForecast(new DateOnly(2026, 11, 21), 1),
                new UpcomingDayForecast(new DateOnly(2026, 11, 22), 0),
                new UpcomingDayForecast(new DateOnly(2026, 11, 23), 0),
                new UpcomingDayForecast(new DateOnly(2026, 11, 24), 0)
            ],
            upcoming.DailyForecast);
    }

    private static (int, int, int) Counts(WeeklyAccuracy week) =>
        (week.ReviewedCount, week.EvaluatedCount, week.CorrectCount);

    private static ReviewEvaluationSample Sample(
        int year, int month, int day, int hour, int minute, AnswerCorrectness? correctness) =>
        new(new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero), correctness);

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject => subject;
    }

    private sealed class FakeRepository : IProgressDashboardRepository
    {
        public string? UserId { get; private set; }

        public DateTimeOffset StartOfUtcDay { get; private set; }

        public DateTimeOffset EvaluationsFrom { get; private set; }

        public DateTimeOffset MissedFrom { get; private set; }

        public Task<ProgressCounts> GetCountsAsync(
            string userId,
            DateTimeOffset now,
            DateTimeOffset startOfUtcDay,
            CancellationToken cancellationToken)
        {
            UserId = userId;
            StartOfUtcDay = startOfUtcDay;
            return Task.FromResult(new ProgressCounts(0, 0, 0, 0, 0, 0, 0));
        }

        public Task<IReadOnlyList<ReviewEvaluationSample>> GetReviewEvaluationsAsync(
            string userId,
            DateTimeOffset from,
            DateTimeOffset until,
            CancellationToken cancellationToken)
        {
            EvaluationsFrom = from;
            return Task.FromResult<IReadOnlyList<ReviewEvaluationSample>>([]);
        }

        public Task<IReadOnlyList<MissedConcept>> GetMissedConceptsAsync(
            string userId,
            DateTimeOffset from,
            DateTimeOffset until,
            int limit,
            CancellationToken cancellationToken)
        {
            MissedFrom = from;
            return Task.FromResult<IReadOnlyList<MissedConcept>>([]);
        }

        public Task<UpcomingScheduleData> GetUpcomingScheduleDataAsync(
            string userId,
            DateTimeOffset now,
            DateTimeOffset until,
            CancellationToken cancellationToken) =>
            Task.FromResult(new UpcomingScheduleData(null, []));
    }
}
