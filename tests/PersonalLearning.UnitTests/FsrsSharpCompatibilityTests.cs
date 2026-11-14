using System.Text.Json;
using FsrsSharp.Configuration;
using FsrsSharp.Core;
using FsrsSharp.Models;

public class FsrsSharpCompatibilityTests
{
    private sealed record CardStateSnapshot(
        Guid CardId,
        State State,
        int? Step,
        double? Stability,
        double? Difficulty,
        DateTimeOffset Due,
        DateTimeOffset? LastReview)
    {
        public static CardStateSnapshot FromCard(Card card) =>
            new(card.CardId, card.State, card.Step, card.Stability, card.Difficulty, card.Due, card.LastReview);

        public Card ToCard() =>
            new(CardId, State, Step, Stability, Difficulty, Due, LastReview);
    }

    private static readonly DateTimeOffset Start =
        DateTimeOffset.Parse("2026-01-01T00:00:00+00:00");

    [Fact]
    public void MatchesReferenceVectorAndRoundTripsSchedulingState()
    {
        var scheduler = new Scheduler(new FsrsConfig { EnableFuzzing = false });

        var card = scheduler.ReviewCard(new Card(), Rating.Good, Start).Card;

        Assert.Equal(State.Learning, card.State);
        Assert.Equal(1, card.Step);
        Assert.Equal(2.3065, card.Stability!.Value, 4);
        Assert.Equal(2.11810397046, card.Difficulty!.Value, 10);
        Assert.Equal(TimeSpan.FromMinutes(10), card.Due - Start);

        var libraryModel = JsonSerializer.Serialize(card);
        Assert.Throws<InvalidOperationException>(() => JsonSerializer.Deserialize<Card>(libraryModel));

        var serialized = JsonSerializer.Serialize(CardStateSnapshot.FromCard(card));
        var snapshot = JsonSerializer.Deserialize<CardStateSnapshot>(serialized);
        Assert.NotNull(snapshot);
        var restored = snapshot.ToCard();

        Assert.Equal(card.CardId, restored.CardId);
        Assert.Equal(card.State, restored.State);
        Assert.Equal(card.Step, restored.Step);
        Assert.Equal(card.Stability, restored.Stability);
        Assert.Equal(card.Difficulty, restored.Difficulty);
        Assert.Equal(card.Due, restored.Due);
        Assert.Equal(card.LastReview, restored.LastReview);
    }
}
