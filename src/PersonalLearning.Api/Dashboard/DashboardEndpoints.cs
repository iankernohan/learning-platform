using PersonalLearning.Application.Dashboard;

namespace PersonalLearning.Api.Dashboard;

public static class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboard(this RouteGroupBuilder api)
    {
        api.MapGet("/dashboard/progress", GetProgressAsync)
            .Produces<ProgressDashboardResponse>(StatusCodes.Status200OK);
        return api;
    }

    private static async Task<IResult> GetProgressAsync(
        ProgressDashboardService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var dashboard = await service.GetAsync(timeProvider.GetUtcNow(), cancellationToken);
        return TypedResults.Ok(new ProgressDashboardResponse(
            new ProgressCountsResponse(
                dashboard.Counts.SourceCount,
                new ConceptCountsResponse(
                    dashboard.Counts.ConceptCount,
                    dashboard.Counts.AcceptedConceptCount,
                    dashboard.Counts.NeedsReviewConceptCount),
                dashboard.Counts.ActiveRetrievalItemCount,
                new DueCountsResponse(dashboard.Counts.DueCount, dashboard.Counts.OverdueCount)),
            dashboard.WeeklyAccuracy
                .Select(week => new WeeklyAccuracyResponse(
                    week.WeekStart.ToString("yyyy-MM-dd"),
                    week.ReviewedCount,
                    week.EvaluatedCount,
                    week.CorrectCount,
                    week.Accuracy))
                .ToArray(),
            dashboard.MissedConcepts
                .Select(concept => new MissedConceptResponse(concept.ConceptId, concept.Name, concept.AgainCount))
                .ToArray(),
            new UpcomingScheduleResponse(
                dashboard.UpcomingSchedule.NextDueAt,
                dashboard.UpcomingSchedule.DueWithin24HoursCount,
                dashboard.UpcomingSchedule.DueWithin7DaysCount,
                dashboard.UpcomingSchedule.DueWithin30DaysCount,
                dashboard.UpcomingSchedule.DailyForecast
                    .Select(day => new UpcomingDayForecastResponse(day.Date.ToString("yyyy-MM-dd"), day.Count))
                    .ToArray())));
    }
}

public sealed record ProgressDashboardResponse(
    ProgressCountsResponse Counts,
    IReadOnlyList<WeeklyAccuracyResponse> WeeklyAccuracy,
    IReadOnlyList<MissedConceptResponse> MissedConcepts,
    UpcomingScheduleResponse UpcomingSchedule);

public sealed record UpcomingScheduleResponse(
    DateTimeOffset? NextDueAt,
    int DueWithin24HoursCount,
    int DueWithin7DaysCount,
    int DueWithin30DaysCount,
    IReadOnlyList<UpcomingDayForecastResponse> DailyForecast);

public sealed record UpcomingDayForecastResponse(string Date, int Count);

public sealed record ProgressCountsResponse(
    int Sources,
    ConceptCountsResponse Concepts,
    int ActiveRetrievalItems,
    DueCountsResponse Due);

public sealed record ConceptCountsResponse(int Total, int Accepted, int NeedsReview);

public sealed record DueCountsResponse(int Due, int Overdue);

public sealed record WeeklyAccuracyResponse(
    string WeekStart,
    int ReviewedCount,
    int EvaluatedCount,
    int CorrectCount,
    double? Accuracy);

public sealed record MissedConceptResponse(Guid ConceptId, string Name, int AgainCount);
