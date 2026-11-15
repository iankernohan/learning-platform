using System.Text.Json;
using FsrsSharp.Configuration;
using FsrsSharp.Core;
using FsrsSharp.Models;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.Scheduling;
using LibraryCard = FsrsSharp.Models.Card;
using LibraryRating = FsrsSharp.Models.Rating;
using LibraryState = FsrsSharp.Models.State;

public sealed class FsrsSchedulingEngineTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-01-01T00:00:00+00:00");

    [Fact]
    public void InitializesNewStateAtTheExplicitTime()
    {
        var cardId = Guid.NewGuid();

        var state = new FsrsSchedulingEngine().Initialize(cardId, Start);

        Assert.Equal(cardId, state.CardId);
        Assert.Equal(SchedulingCardState.New, state.State);
        Assert.Null(state.Step);
        Assert.Null(state.Stability);
        Assert.Null(state.Difficulty);
        Assert.Equal(Start, state.Due);
        Assert.Null(state.LastReview);
    }

    [Theory]
    [InlineData(SchedulingRating.Again, LibraryRating.Again)]
    [InlineData(SchedulingRating.Hard, LibraryRating.Hard)]
    [InlineData(SchedulingRating.Good, LibraryRating.Good)]
    [InlineData(SchedulingRating.Easy, LibraryRating.Easy)]
    public void MapsEveryConfirmedRatingAndUsesTheSuppliedReviewTime(
        SchedulingRating rating,
        LibraryRating libraryRating)
    {
        var cardId = Guid.NewGuid();
        var reviewTime = Start.AddDays(3);
        var engine = new FsrsSchedulingEngine();
        var initial = engine.Initialize(cardId, Start);

        var actual = engine.Review(initial, rating, reviewTime);
        var expected = new Scheduler(new FsrsConfig
        {
            DesiredRetention = 0.9,
            EnableFuzzing = false
        }).ReviewCard(
            new LibraryCard(cardId, LibraryState.New, null, null, null, Start, null),
            libraryRating,
            reviewTime).Card;

        AssertMatchesCard(expected, actual);
        Assert.Equal(reviewTime, actual.LastReview);
    }

    [Fact]
    public void UsesNinetyPercentRetentionAndMatchesTheDocumentedReferenceVector()
    {
        var state = new FsrsSchedulingEngine().Review(
            new FsrsSchedulingEngine().Initialize(Guid.NewGuid(), Start),
            SchedulingRating.Good,
            Start);

        Assert.Equal(SchedulingCardState.Learning, state.State);
        Assert.Equal(1, state.Step);
        Assert.Equal(2.3065, state.Stability!.Value, 4);
        Assert.Equal(2.11810397046, state.Difficulty!.Value, 10);
        Assert.Equal(TimeSpan.FromMinutes(10), state.Due - Start);
    }

    [Fact]
    public void ApplicationStateJsonRoundTripPreservesAllLibraryFieldsForTheNextReview()
    {
        var cardId = Guid.NewGuid();
        var card = new LibraryCard(
            cardId,
            LibraryState.Review,
            null,
            12.5,
            4.25,
            Start.AddDays(20),
            Start.AddDays(5));
        var state = new SchedulingState(
            card.CardId,
            SchedulingCardState.Review,
            card.Step,
            card.Stability,
            card.Difficulty,
            card.Due,
            card.LastReview);
        var restored = JsonSerializer.Deserialize<SchedulingState>(JsonSerializer.Serialize(state));
        Assert.NotNull(restored);

        var actual = new FsrsSchedulingEngine().Review(restored, SchedulingRating.Hard, Start.AddDays(25));
        var expected = new Scheduler(new FsrsConfig
        {
            DesiredRetention = 0.9,
            EnableFuzzing = false
        }).ReviewCard(card, LibraryRating.Hard, Start.AddDays(25)).Card;

        AssertMatchesCard(expected, actual);
    }

    [Fact]
    public void DesiredRetentionCanBeConfigured()
    {
        var cardId = Guid.NewGuid();
        var state = new SchedulingState(
            cardId,
            SchedulingCardState.Review,
            null,
            12.5,
            4.25,
            Start,
            Start.AddDays(-12));
        var reviewedAt = Start.AddDays(10);
        var scheduler = new Scheduler(new FsrsConfig
        {
            DesiredRetention = 0.8,
            EnableFuzzing = false
        });

        var actual = new FsrsSchedulingEngine(0.8).Review(state, SchedulingRating.Good, reviewedAt);
        var expected = scheduler.ReviewCard(
            new LibraryCard(
                cardId,
                LibraryState.Review,
                null,
                12.5,
                4.25,
                Start,
                Start.AddDays(-12)),
            LibraryRating.Good,
            reviewedAt).Card;

        AssertMatchesCard(expected, actual);
    }

    private static void AssertMatchesCard(LibraryCard expected, SchedulingState actual)
    {
        Assert.Equal(expected.CardId, actual.CardId);
        Assert.Equal(expected.State.ToString(), actual.State.ToString());
        Assert.Equal(expected.Step, actual.Step);
        Assert.Equal(expected.Stability, actual.Stability);
        Assert.Equal(expected.Difficulty, actual.Difficulty);
        Assert.Equal(expected.Due, actual.Due);
        Assert.Equal(expected.LastReview, actual.LastReview);
    }
}
