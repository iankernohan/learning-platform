using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class RetrievalItemSchedulingStateRecord
{
    private RetrievalItemSchedulingStateRecord()
    {
        State = null!;
    }

    private RetrievalItemSchedulingStateRecord(Guid retrievalItemId, SchedulingState state)
    {
        RetrievalItemId = retrievalItemId;
        SetState(state);
    }

    public Guid RetrievalItemId { get; private set; }

    public Guid CardId { get; private set; }

    public string State { get; private set; } = null!;

    public int? Step { get; private set; }

    public double? Stability { get; private set; }

    public double? Difficulty { get; private set; }

    public DateTimeOffset Due { get; private set; }

    public DateTimeOffset? LastReview { get; private set; }

    public static RetrievalItemSchedulingStateRecord From(Guid retrievalItemId, SchedulingState state) =>
        new(retrievalItemId, state);

    public SchedulingState ToSchedulingState() =>
        new(
            CardId,
            Enum.Parse<SchedulingCardState>(State, ignoreCase: false),
            Step,
            Stability,
            Difficulty,
            Due,
            LastReview);

    public void SetState(SchedulingState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.CardId != RetrievalItemId || !Enum.IsDefined(state.State))
        {
            throw new ArgumentException("The scheduling state does not match its retrieval item.", nameof(state));
        }

        CardId = state.CardId;
        State = state.State.ToString();
        Step = state.Step;
        Stability = state.Stability;
        Difficulty = state.Difficulty;
        Due = state.Due.ToUniversalTime();
        LastReview = state.LastReview?.ToUniversalTime();
    }
}
