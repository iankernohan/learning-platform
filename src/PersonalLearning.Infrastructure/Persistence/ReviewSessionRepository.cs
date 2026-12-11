using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Infrastructure.Persistence;

public sealed class ReviewSessionRepository(LearningDbContext dbContext) : IReviewSessionRepository
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

    public async Task<ReviewSelectionContext> GetSelectionContextAsync(
        string userId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return await LoadSelectionContextAsync(userId, now.ToUniversalTime(), cancellationToken);
    }

    public async Task<ReviewSession?> StartOrResumeAsync(
        string userId,
        DateTimeOffset now,
        Func<ReviewSelectionContext, IReadOnlyList<ReviewSelectionItem>> selectItems,
        CancellationToken cancellationToken,
        ReviewSessionLaunchScope? scope = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(selectItems);
        now = now.ToUniversalTime();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({userId}, 0))",
                cancellationToken);

            var existing = await dbContext.ReviewSessions
                .Include(session => session.Items)
                .Where(session => session.UserId == userId && session.CompletedAt == null)
                .OrderByDescending(session => session.StartedAt)
                .ThenBy(session => session.Id)
                .FirstOrDefaultAsync(cancellationToken);

            var requestedConceptId = scope?.ConceptId;
            var includeEarlyNew = scope?.IncludeEarlyNew ?? false;

            if (existing is not null &&
                await ExistingSessionMatchesScopeAsync(
                    existing,
                    userId,
                    now,
                    requestedConceptId,
                    includeEarlyNew,
                    cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return existing;
            }

            var selectionContext = await LoadSelectionContextAsync(
                userId,
                now,
                cancellationToken,
                ignoreUnfinishedSessionId: existing?.Id);
            var selectedItems = selectItems(selectionContext);
            if (selectedItems.Count == 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }

            existing?.Complete(now);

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
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<ReviewSession?> EndAsync(
        Guid sessionId,
        string userId,
        DateTimeOffset endedAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        endedAt = endedAt.ToUniversalTime();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM review_sessions WHERE \"Id\" = {sessionId} AND \"UserId\" = {userId} FOR UPDATE",
                cancellationToken);

            var session = await dbContext.ReviewSessions
                .Include(reviewSession => reviewSession.Items)
                .SingleOrDefaultAsync(
                    reviewSession => reviewSession.Id == sessionId && reviewSession.UserId == userId,
                    cancellationToken);
            if (session is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }

            if (session.CompletedAt is null)
            {
                session.Complete(endedAt);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return session;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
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

    public async Task<ReviewAnswerContext?> GetCurrentAnswerContextAsync(
        Guid sessionId,
        string userId,
        CancellationToken cancellationToken)
    {
        var session = await dbContext.ReviewSessions
            .AsNoTracking()
            .Include(reviewSession => reviewSession.Items)
            .SingleOrDefaultAsync(
                reviewSession => reviewSession.Id == sessionId && reviewSession.UserId == userId,
                cancellationToken);
        var current = session?.Items.SingleOrDefault(item => item.Order == session.CurrentItemIndex);
        if (session is null || current is null)
        {
            return null;
        }

        var retrievalItem = await dbContext.RetrievalItems
            .AsNoTracking()
            .Include(item => item.ConceptLinks)
            .SingleOrDefaultAsync(
                item => item.Id == current.RetrievalItemId && item.UserId == userId,
                cancellationToken);
        if (retrievalItem is null || !retrievalItem.IsActive)
        {
            throw new ReviewSessionConflictException();
        }

        var source = await dbContext.LearningSources
            .AsNoTracking()
            .SingleOrDefaultAsync(
                learningSource => learningSource.Id == retrievalItem.SourceId &&
                                  learningSource.UserId == userId,
                cancellationToken);
        if (source is null)
        {
            throw new ReviewSessionConflictException();
        }

        var conceptIds = retrievalItem.ConceptLinks.Select(link => link.ConceptId).ToArray();
        var concepts = await dbContext.KnowledgeConcepts
            .AsNoTracking()
            .Where(concept => concept.UserId == userId && conceptIds.Contains(concept.Id))
            .ToArrayAsync(cancellationToken);
        if (concepts.Length != conceptIds.Length ||
            concepts.Any(concept => concept.ReviewStatus != KnowledgeReviewStatus.Accepted))
        {
            throw new ReviewSessionConflictException();
        }

        var evidence = retrievalItem.ConceptLinks
            .Select(link => link.Evidence)
            .Append(retrievalItem.RelationshipEvidence)
            .Where(excerpt => !string.IsNullOrWhiteSpace(excerpt))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (evidence.Length == 0 ||
            evidence.Any(excerpt => !source.OriginalContent.Contains(excerpt, StringComparison.Ordinal)))
        {
            throw new ReviewSessionConflictException();
        }

        if (retrievalItem.RelationshipId is Guid relationshipId)
        {
            var relationshipApproved = await dbContext.KnowledgeRelationships
                .AsNoTracking()
                .AnyAsync(relationship =>
                    relationship.Id == relationshipId &&
                    relationship.UserId == userId &&
                    relationship.SourceId == source.Id &&
                    relationship.ReviewStatus == KnowledgeReviewStatus.Accepted,
                    cancellationToken);
            if (!relationshipApproved)
            {
                throw new ReviewSessionConflictException();
            }
        }

        return new ReviewAnswerContext(
            session.Id,
            current.Id,
            retrievalItem.Id,
            current.Order,
            current.Prompt,
            retrievalItem.ReferenceAnswer,
            retrievalItem.EvaluationRubric,
            evidence,
            current.Answer,
            current.FollowUpAnswer,
            current.EvaluationJson,
            current.CompletedAt,
            session.CompletedAt,
            current.FollowUpTurnsJson);
    }

    public async Task<bool> SaveEvaluationAsync(
        Guid sessionId,
        string userId,
        Guid sessionItemId,
        string answer,
        string? followUpAnswer,
        string evaluationJson,
        CancellationToken cancellationToken,
        string? followUpTurnsJson = null,
        string? expectedPriorFollowUpTurnsJson = null,
        string? expectedPriorFollowUpAnswer = null)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM review_sessions WHERE \"Id\" = {sessionId} AND \"UserId\" = {userId} FOR UPDATE",
                cancellationToken);
            var session = await dbContext.ReviewSessions
                .Include(reviewSession => reviewSession.Items)
                .SingleOrDefaultAsync(
                    reviewSession => reviewSession.Id == sessionId && reviewSession.UserId == userId,
                    cancellationToken);
            var current = session?.Items.SingleOrDefault(item => item.Order == session.CurrentItemIndex);
            if (session is null || current?.Id != sessionItemId || current.CompletedAt is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                return false;
            }

            if (current.EvaluationJson is not null)
            {
                var sameAnswer = current.Answer == answer;
                if (sameAnswer && followUpAnswer is not null)
                {
                    if (current.FollowUpTurnsJson == expectedPriorFollowUpTurnsJson &&
                        current.FollowUpAnswer == expectedPriorFollowUpAnswer)
                    {
                        current.SetEvaluation(answer, followUpAnswer, evaluationJson, followUpTurnsJson);
                        await dbContext.SaveChangesAsync(cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                        return true;
                    }

                    var sameFollowUp = current.FollowUpAnswer == followUpAnswer &&
                        current.FollowUpTurnsJson == followUpTurnsJson;
                    await transaction.CommitAsync(cancellationToken);
                    return sameFollowUp;
                }

                var sameSubmission = sameAnswer &&
                    followUpAnswer is null &&
                    current.FollowUpAnswer is null &&
                    current.FollowUpTurnsJson is null;
                await transaction.CommitAsync(cancellationToken);
                return sameSubmission;
            }

            current.SetEvaluation(answer, followUpAnswer, evaluationJson, followUpTurnsJson);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<ReviewConfirmationResult> ConfirmCurrentItemAsync(
        Guid sessionId,
        string userId,
        Guid sessionItemId,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        Func<SchedulingState, SchedulingState> review,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        reviewedAt = reviewedAt.ToUniversalTime();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM review_sessions WHERE \"Id\" = {sessionId} AND \"UserId\" = {userId} FOR UPDATE",
                cancellationToken);
            var existing = await dbContext.ReviewLogs
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    log => log.UserId == userId && log.ReviewSessionItemId == sessionItemId,
                    cancellationToken);
            if (existing is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                return existing.ConfirmedRating == rating.ToString()
                    ? ReviewConfirmationResult.AlreadyConfirmed
                    : ReviewConfirmationResult.Conflict;
            }

            var session = await dbContext.ReviewSessions
                .Include(reviewSession => reviewSession.Items)
                .SingleOrDefaultAsync(
                    reviewSession => reviewSession.Id == sessionId && reviewSession.UserId == userId,
                    cancellationToken);
            if (session is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return ReviewConfirmationResult.NotFound;
            }

            var item = session.Items.SingleOrDefault(candidate => candidate.Id == sessionItemId);
            if (item is null ||
                item.Order != session.CurrentItemIndex ||
                item.CompletedAt is not null ||
                string.IsNullOrWhiteSpace(item.Answer) ||
                string.IsNullOrWhiteSpace(item.EvaluationJson))
            {
                await transaction.CommitAsync(cancellationToken);
                return ReviewConfirmationResult.Conflict;
            }

            var evaluation = System.Text.Json.JsonSerializer.Deserialize<AnswerEvaluationResult>(
                item.EvaluationJson,
                JsonOptions);
            if (evaluation is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return ReviewConfirmationResult.Conflict;
            }

            var state = await dbContext.RetrievalItemSchedulingStates
                .FromSqlInterpolated($"""
                    SELECT state.*
                    FROM retrieval_item_scheduling_states AS state
                    WHERE state."RetrievalItemId" = {item.RetrievalItemId}
                      AND EXISTS (
                          SELECT 1
                          FROM retrieval_items AS retrieval
                          WHERE retrieval."Id" = state."RetrievalItemId"
                            AND retrieval."UserId" = {userId})
                    FOR UPDATE OF state
                    """)
                .SingleOrDefaultAsync(cancellationToken);
            if (state is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return ReviewConfirmationResult.NotFound;
            }

            var updatedState = review(state.ToSchedulingState());
            state.SetState(updatedState);
            dbContext.ReviewLogs.Add(new ReviewLog(
                userId,
                item.Id,
                item.RetrievalItemId,
                reviewedAt,
                item.Prompt,
                item.ExerciseType,
                item.Answer,
                item.FollowUpAnswer,
                item.EvaluationJson,
                evaluation.SuggestedRating.ToString(),
                rating.ToString(),
                System.Text.Json.JsonSerializer.Serialize(updatedState, JsonOptions)));
            session.CompleteCurrentItem(item, reviewedAt);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ReviewConfirmationResult.Confirmed;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(
        string userId,
        int limit,
        CancellationToken cancellationToken) =>
        await dbContext.ReviewLogs
            .AsNoTracking()
            .Where(log => log.UserId == userId)
            .OrderByDescending(log => log.ReviewedAt)
            .ThenByDescending(log => log.Id)
            .Take(limit)
            .ToArrayAsync(cancellationToken);

    private async Task<bool> ExistingSessionMatchesScopeAsync(
        ReviewSession existing,
        string userId,
        DateTimeOffset now,
        Guid? requestedConceptId,
        bool includeEarlyNew,
        CancellationToken cancellationToken)
    {
        if (requestedConceptId is null && !includeEarlyNew)
        {
            return true;
        }

        var existingItemIds = existing.Items
            .Select(item => item.RetrievalItemId)
            .Distinct()
            .ToArray();

        if (requestedConceptId is not null && existingItemIds.Length > 0)
        {
            var matchingConceptItemCount = await (
                from link in dbContext.RetrievalItemConcepts.AsNoTracking()
                join concept in dbContext.KnowledgeConcepts.AsNoTracking()
                    on link.ConceptId equals concept.Id
                where existingItemIds.Contains(link.RetrievalItemId) &&
                      link.ConceptId == requestedConceptId.Value &&
                      concept.UserId == userId
                select link.RetrievalItemId)
                .Distinct()
                .CountAsync(cancellationToken);

            if (matchingConceptItemCount != existingItemIds.Length)
            {
                return false;
            }
        }

        if (includeEarlyNew)
        {
            var hasEarlyNewInExisting = existingItemIds.Length > 0 &&
                await dbContext.RetrievalItemSchedulingStates
                    .AsNoTracking()
                    .AnyAsync(
                        state => existingItemIds.Contains(state.RetrievalItemId) &&
                                 state.State == nameof(SchedulingCardState.New) &&
                                 state.Due > now,
                        cancellationToken);

            if (!hasEarlyNewInExisting)
            {
                var hasEligibleEarlyNew = await (
                    from item in dbContext.RetrievalItems.AsNoTracking()
                    join state in dbContext.RetrievalItemSchedulingStates.AsNoTracking()
                        on item.Id equals state.RetrievalItemId
                    where item.UserId == userId &&
                          item.IsActive &&
                          state.State == nameof(SchedulingCardState.New) &&
                          state.LastReview == null &&
                          state.Due > now &&
                          (requestedConceptId == null ||
                           dbContext.RetrievalItemConcepts.Any(link =>
                               link.RetrievalItemId == item.Id &&
                               link.ConceptId == requestedConceptId.Value))
                    select item.Id)
                    .AnyAsync(cancellationToken);

                if (hasEligibleEarlyNew)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private async Task<ReviewSelectionContext> LoadSelectionContextAsync(
        string userId,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? ignoreUnfinishedSessionId = null)
    {
        var candidates = await (
            from item in dbContext.RetrievalItems.AsNoTracking()
            join state in dbContext.RetrievalItemSchedulingStates.AsNoTracking()
                on item.Id equals state.RetrievalItemId
            join source in dbContext.LearningSources.AsNoTracking()
                on item.SourceId equals source.Id into sources
            from source in sources.DefaultIfEmpty()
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
                state.LastReview,
                source != null ? source.Subject : null,
                source != null ? source.Topic : null))
            .ToArrayAsync(cancellationToken);

        var candidateIds = candidates.Select(candidate => candidate.Id).ToArray();
        var conceptLinks = candidateIds.Length == 0
            ? []
            : await (
                from link in dbContext.RetrievalItemConcepts.AsNoTracking()
                join concept in dbContext.KnowledgeConcepts.AsNoTracking()
                    on link.ConceptId equals concept.Id
                where candidateIds.Contains(link.RetrievalItemId) &&
                      concept.UserId == userId &&
                      concept.ReviewStatus != KnowledgeReviewStatus.Rejected
                select new
                {
                    link.RetrievalItemId,
                    concept.Id,
                    concept.Name
                })
                .ToArrayAsync(cancellationToken);

        var conceptsByItemId = conceptLinks
            .GroupBy(entry => entry.RetrievalItemId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ReviewSelectionCandidateConcept>)group
                    .Select(entry => new ReviewSelectionCandidateConcept(entry.Id, entry.Name))
                    .DistinctBy(concept => concept.ConceptId)
                    .ToArray());

        var utcDayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var nextUtcDayStart = utcDayStart.AddDays(1);
        var newItemsPresentedToday = await dbContext.ReviewSessions
            .Where(session =>
                session.UserId == userId &&
                session.StartedAt >= utcDayStart &&
                session.StartedAt < nextUtcDayStart)
            .SelectMany(session => session.Items, (session, item) => new { session, item })
            .Where(entry =>
                entry.item.IsNew &&
                (entry.item.CompletedAt != null ||
                 (entry.session.CompletedAt == null &&
                  (ignoreUnfinishedSessionId == null || entry.session.Id != ignoreUnfinishedSessionId.Value))))
            .Select(entry => entry.item.RetrievalItemId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

        return new ReviewSelectionContext(
            candidates
                .Select(candidate => candidate.ToCandidate(
                    conceptsByItemId.GetValueOrDefault(candidate.Id)))
                .ToArray(),
            newItemsPresentedToday);
    }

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
        DateTimeOffset? LastReview,
        string? Subject,
        string? Topic)
    {
        public ReviewSelectionCandidate ToCandidate(
            IReadOnlyList<ReviewSelectionCandidateConcept>? concepts = null) =>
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
                    LastReview),
                Subject,
                Topic,
                concepts);
    }
}
