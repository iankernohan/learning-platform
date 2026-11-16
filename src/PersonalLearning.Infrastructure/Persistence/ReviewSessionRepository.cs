using Microsoft.EntityFrameworkCore;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewSessionRepository(LearningDbContext dbContext) : IReviewSessionRepository
{
    public async Task<ReviewSession?> StartOrResumeAsync(
        string userId,
        DateTimeOffset now,
        Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(selectItems);
        now = now.ToUniversalTime();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({userId}, 0))",
            cancellationToken);

        var existing = await dbContext.ReviewSessions
            .Include(session => session.Items)
            .Where(session => session.UserId == userId && session.CompletedAt == null)
            .OrderByDescending(session => session.StartedAt)
            .ThenBy(session => session.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return existing;
        }

        var candidates = await (
            from item in dbContext.RetrievalItems.AsNoTracking()
            join state in dbContext.RetrievalItemSchedulingStates.AsNoTracking()
                on item.Id equals state.RetrievalItemId
            where item.UserId == userId && item.IsActive
            select new CandidateProjection(
                item.Id,
                item.Prompt,
                item.ExerciseType,
                item.CreatedAt,
                state.CardId,
                state.State,
                state.Step,
                state.Stability,
                state.Difficulty,
                state.Due,
                state.LastReview))
            .ToArrayAsync(cancellationToken);
        var utcDayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var nextUtcDayStart = utcDayStart.AddDays(1);
        var newItemsPresentedToday = await dbContext.ReviewSessions
            .Where(session =>
                session.UserId == userId &&
                session.StartedAt >= utcDayStart &&
                session.StartedAt < nextUtcDayStart)
            .SelectMany(session => session.Items)
            .Where(item => item.IsNew)
            .Select(item => item.RetrievalItemId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

        var selectionContext = new ReviewSelectionContext(
            candidates.Select(candidate => candidate.ToCandidate()).ToArray(),
            newItemsPresentedToday);
        var selectedItems = selectItems(selectionContext);
        if (selectedItems.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var session = new ReviewSession(userId, now);
        foreach (var (selection, order) in selectedItems.Select((selection, order) => (selection, order)))
        {
            session.AddItem(new ReviewSessionItem(
                session.Id,
                userId,
                selection.RetrievalItemId,
                order,
                selection.Prompt,
                selection.ExerciseType,
                selection.IsNew));
        }

        dbContext.ReviewSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return session;
    }

    public Task<ReviewSession?> GetByIdAndUserAsync(
        Guid sessionId,
        string userId,
        CancellationToken cancellationToken) =>
        dbContext.ReviewSessions
            .AsNoTracking()
            .Include(session => session.Items)
            .SingleOrDefaultAsync(
                session => session.Id == sessionId && session.UserId == userId,
                cancellationToken);

    private sealed record CandidateProjection(
        Guid Id,
        string Prompt,
        PersonalLearning.Domain.RetrievalItems.RetrievalExerciseType ExerciseType,
        DateTimeOffset CreatedAt,
        Guid CardId,
        string State,
        int? Step,
        double? Stability,
        double? Difficulty,
        DateTimeOffset Due,
        DateTimeOffset? LastReview)
    {
        public ReviewSelectionCandidate ToCandidate() =>
            new(
                Id,
                Prompt,
                ExerciseType,
                true,
                CreatedAt,
                new SchedulingState(
                    CardId,
                    Enum.Parse<SchedulingCardState>(State, ignoreCase: false),
                    Step,
                    Stability,
                    Difficulty,
                    Due,
                    LastReview));
    }
}
