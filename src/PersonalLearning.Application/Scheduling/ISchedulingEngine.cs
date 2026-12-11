namespace PersonalLearning.Application.Scheduling;

public interface ISchedulingEngine
{
    SchedulingState Initialize(Guid cardId, DateTimeOffset createdAt);

    SchedulingState Review(
        SchedulingState state,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        double? desiredRetention = null);

    IReadOnlyDictionary<SchedulingRating, SchedulingState> PreviewRatings(
        SchedulingState state,
        DateTimeOffset now,
        double? desiredRetention = null);

    double GetRetrievability(SchedulingState state, DateTimeOffset now);
}
