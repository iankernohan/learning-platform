using FsrsSharp.Configuration;
using FsrsSharp.Core;
using FsrsSharp.Models;
using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Infrastructure.Scheduling;

public sealed class FsrsSchedulingEngine : ISchedulingEngine
{
    public const double DefaultDesiredRetention = 0.9;
    public static readonly TimeSpan DefaultInitialRecallDelay = TimeSpan.FromHours(24);

    private readonly Scheduler _scheduler;

    public FsrsSchedulingEngine(double desiredRetention = DefaultDesiredRetention)
    {
        _scheduler = CreateScheduler(desiredRetention);
    }

    public SchedulingState Initialize(Guid cardId, DateTimeOffset createdAt)
    {
        if (cardId == Guid.Empty)
        {
            throw new ArgumentException("A card ID is required.", nameof(cardId));
        }

        return FromCard(new Card(
            cardId,
            State.New,
            null,
            null,
            null,
            createdAt.ToUniversalTime().Add(DefaultInitialRecallDelay),
            null));
    }

    public SchedulingState Review(
        SchedulingState state,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        double? desiredRetention = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!Enum.IsDefined(rating))
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        var scheduler = desiredRetention is null
            ? _scheduler
            : CreateScheduler(desiredRetention.Value);
        return FromCard(scheduler.ReviewCard(
            ToCard(state),
            MapRating(rating),
            reviewedAt.ToUniversalTime()).Card);
    }

    public IReadOnlyDictionary<SchedulingRating, SchedulingState> PreviewRatings(
        SchedulingState state,
        DateTimeOffset now,
        double? desiredRetention = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var scheduler = desiredRetention is null
            ? _scheduler
            : CreateScheduler(desiredRetention.Value);
        var card = ToCard(state);
        var utcNow = now.ToUniversalTime();

        return new Dictionary<SchedulingRating, SchedulingState>
        {
            [SchedulingRating.Again] = FromCard(scheduler.ReviewCard(card.Copy(), Rating.Again, utcNow).Card),
            [SchedulingRating.Hard] = FromCard(scheduler.ReviewCard(card.Copy(), Rating.Hard, utcNow).Card),
            [SchedulingRating.Good] = FromCard(scheduler.ReviewCard(card.Copy(), Rating.Good, utcNow).Card),
            [SchedulingRating.Easy] = FromCard(scheduler.ReviewCard(card.Copy(), Rating.Easy, utcNow).Card)
        };
    }

    public double GetRetrievability(SchedulingState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        return _scheduler.GetCardRetrievability(ToCard(state), now.ToUniversalTime());
    }

    private static Scheduler CreateScheduler(double desiredRetention)
    {
        if (!double.IsFinite(desiredRetention) || desiredRetention is <= 0 or >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredRetention));
        }

        return new Scheduler(new FsrsConfig
        {
            DesiredRetention = desiredRetention,
            EnableFuzzing = false,
            LearningSteps = [],
            RelearningSteps = []
        });
    }

    private static Card ToCard(SchedulingState state)
    {
        if (state.CardId == Guid.Empty || !Enum.IsDefined(state.State))
        {
            throw new ArgumentException("The scheduling state is invalid.", nameof(state));
        }

        return new Card(
            state.CardId,
            Enum.Parse<State>(state.State.ToString(), ignoreCase: false),
            state.Step,
            state.Stability,
            state.Difficulty,
            state.Due.ToUniversalTime(),
            state.LastReview?.ToUniversalTime());
    }

    private static SchedulingState FromCard(Card card) =>
        new(
            card.CardId,
            Enum.Parse<SchedulingCardState>(card.State.ToString(), ignoreCase: false),
            card.Step,
            card.Stability,
            card.Difficulty,
            card.Due.ToUniversalTime(),
            card.LastReview?.ToUniversalTime());

    private static Rating MapRating(SchedulingRating rating) =>
        rating switch
        {
            SchedulingRating.Again => Rating.Again,
            SchedulingRating.Hard => Rating.Hard,
            SchedulingRating.Good => Rating.Good,
            SchedulingRating.Easy => Rating.Easy,
            _ => throw new ArgumentOutOfRangeException(nameof(rating))
        };
}
