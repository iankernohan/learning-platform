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
    public void InitializesNewStateWithTwentyFourHourDelayInUtc()
    {
        var cardId = Guid.NewGuid();
        var localCreatedAt = DateTimeOffset.Parse("2026-01-01T05:30:00+05:30");

        var state = new FsrsSchedulingEngine().Initialize(cardId, localCreatedAt);

        Assert.Equal(cardId, state.CardId);
        Assert.Equal(SchedulingCardState.New, state.State);
        Assert.Null(state.Step);
        Assert.Null(state.Stability);
        Assert.Null(state.Difficulty);
        Assert.Equal(Start.AddHours(24), state.Due);
        Assert.Equal(TimeSpan.Zero, state.Due.Offset);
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
            EnableFuzzing = false,
            LearningSteps = [],
            RelearningSteps = []
        }).ReviewCard(
            new LibraryCard(cardId, LibraryState.New, null, null, null, Start.AddHours(24), null),
            libraryRating,
            reviewTime).Card;

        AssertMatchesCard(expected, actual);
        Assert.Equal(reviewTime, actual.LastReview);
    }

    [Theory]
    [InlineData(SchedulingRating.Again, 1)]
    [InlineData(SchedulingRating.Hard, 1)]
    [InlineData(SchedulingRating.Good, 2)]
    [InlineData(SchedulingRating.Easy, 8)]
    public void DayScaleModeGraduatesNewCardsDirectlyToReviewWithMultiDayIntervals(
        SchedulingRating rating,
        int expectedDays)
    {
        var reviewTime = Start.AddHours(24);
        var engine = new FsrsSchedulingEngine();
        var initial = engine.Initialize(Guid.NewGuid(), Start);

        var state = engine.Review(initial, rating, reviewTime);

        Assert.Equal(SchedulingCardState.Review, state.State);
        Assert.Null(state.Step);
        Assert.Equal(TimeSpan.FromDays(expectedDays), state.Due - reviewTime);
        if (rating == SchedulingRating.Good)
        {
            Assert.Equal(2.3065, state.Stability!.Value, 4);
            Assert.Equal(2.11810397046, state.Difficulty!.Value, 10);
        }
    }

    [Theory]
    [InlineData(SchedulingCardState.Learning, 1)]
    [InlineData(SchedulingCardState.Relearning, 0)]
    public void PreExistingLearningAndRelearningCardsTransitionCleanlyToReview(
        SchedulingCardState legacyState,
        int step)
    {
        var cardId = Guid.NewGuid();
        var reviewTime = Start.AddDays(2);
        var legacyCard = new SchedulingState(
            cardId,
            legacyState,
            step,
            2.3065,
            2.11810397046,
            reviewTime,
            Start.AddDays(1));
        var engine = new FsrsSchedulingEngine();

        foreach (var rating in Enum.GetValues<SchedulingRating>())
        {
            var updated = engine.Review(legacyCard, rating, reviewTime);

            Assert.Equal(SchedulingCardState.Review, updated.State);
            Assert.Null(updated.Step);
            Assert.True(updated.Due - reviewTime >= TimeSpan.FromDays(1));
            Assert.Equal(reviewTime, updated.LastReview);
        }
    }

    [Fact]
    public void PreviewRatingsMatchesReviewAcrossAllRatingsWithoutMutatingInputState()
    {
        var engine = new FsrsSchedulingEngine();
        var newCard = engine.Initialize(Guid.NewGuid(), Start);
        var reviewCard = new SchedulingState(
            Guid.NewGuid(),
            SchedulingCardState.Review,
            null,
            12.5,
            4.25,
            Start.AddDays(20),
            Start.AddDays(5));
        var previewAt = Start.AddDays(25);

        var newPreview = engine.PreviewRatings(newCard, Start.AddHours(24));
        var reviewPreview = engine.PreviewRatings(reviewCard, previewAt, desiredRetention: 0.8);

        foreach (var rating in Enum.GetValues<SchedulingRating>())
        {
            Assert.Equal(engine.Review(newCard, rating, Start.AddHours(24)), newPreview[rating]);
            Assert.Equal(engine.Review(reviewCard, rating, previewAt, desiredRetention: 0.8), reviewPreview[rating]);
        }

        Assert.Equal(SchedulingCardState.New, newCard.State);
        Assert.Null(newCard.LastReview);
        Assert.Equal(Start.AddDays(20), reviewCard.Due);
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
            EnableFuzzing = false,
            LearningSteps = [],
            RelearningSteps = []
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
            EnableFuzzing = false,
            LearningSteps = [],
            RelearningSteps = []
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
