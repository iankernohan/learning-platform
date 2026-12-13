namespace PersonalLearning.Domain.ReviewSessions;

public sealed class ReviewSession
{
    private ReviewSession()
    {
        UserId = null!;
        Items = [];
    }

    public ReviewSession(string userId, DateTimeOffset startedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        Id = Guid.NewGuid();
        UserId = userId;
        StartedAt = startedAt.ToUniversalTime();
        Items = [];
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public int CurrentItemIndex { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public ICollection<ReviewSessionItem> Items { get; private set; }

    public void AddItem(ReviewSessionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.SessionId != Id ||
            item.UserId != UserId ||
            item.Order != Items.Count ||
            CompletedAt is not null)
        {
            throw new ArgumentException("The review session item is invalid.", nameof(item));
        }

        Items.Add(item);
    }

    public void Complete(DateTimeOffset completedAt)
    {
        if (CompletedAt is not null)
        {
            return;
        }

        CompletedAt = completedAt.ToUniversalTime();
    }

    public void CompleteCurrentItem(ReviewSessionItem item, DateTimeOffset completedAt)
    {
        ArgumentNullException.ThrowIfNull(item);
        var current = Items.OrderBy(sessionItem => sessionItem.Order)
            .Skip(CurrentItemIndex)
            .FirstOrDefault();
        if (CompletedAt is not null || current?.Id != item.Id)
        {
            throw new InvalidOperationException("The review session item is not current.");
        }

        item.Complete(completedAt);
        CurrentItemIndex++;
        if (CurrentItemIndex == Items.Count)
        {
            Complete(completedAt);
        }
    }

    public void ReconcileRemainingItems(DateTimeOffset now)
    {
        var ordered = Items.OrderBy(item => item.Order).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Order != i)
            {
                ordered[i].UpdateOrder(i);
            }
        }

        CurrentItemIndex = ordered.Count(item => item.CompletedAt is not null);
        if (CompletedAt is null && ordered.Count > 0 && CurrentItemIndex == ordered.Count)
        {
            Complete(now);
        }
    }
}
