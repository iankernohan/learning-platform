using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.ReviewPreferences;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Domain.ReviewSessions;

namespace PersonalLearning.Application.ReviewSessions;

public sealed class ReviewSessionService(
    ICurrentUser currentUser,
    IReviewSessionRepository repository,
    ReviewPreferencesService preferencesService,
    ReviewSelectionPolicy selectionPolicy,
    IProviderConsentGate providerConsent,
    IAnswerEvaluator answerEvaluator,
    PedagogicalAnswerEvaluationValidator evaluationValidator,
    ISchedulingEngine schedulingEngine)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<DueReviewsSummary> GetDueSummaryAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();
        var preferences = await GetPreferencesAsync(cancellationToken);
        var context = await repository.GetSelectionContextAsync(currentUser.Subject, utcNow, cancellationToken);
        return BuildDueSummary(context, preferences, utcNow, schedulingEngine);
    }

    internal static DueReviewsSummary BuildDueSummary(
        ReviewSelectionContext context,
        ReviewPreferencesRecord preferences,
        DateTimeOffset utcNow,
        ISchedulingEngine schedulingEngine) =>
        BuildDueSummaryWithLatestDue(context, preferences, utcNow, schedulingEngine).Summary;

    internal static (DueReviewsSummary Summary, DateTimeOffset? LatestDueAt) BuildDueSummaryWithLatestDue(
        ReviewSelectionContext context,
        ReviewPreferencesRecord preferences,
        DateTimeOffset utcNow,
        ISchedulingEngine schedulingEngine)
    {
        var startOfUtcDay = new DateTimeOffset(utcNow.UtcDateTime.Date, TimeSpan.Zero);

        var dueReviewCandidates = context.Candidates
            .Where(candidate =>
                candidate.IsActive &&
                candidate.SchedulingState.State != SchedulingCardState.New &&
                candidate.SchedulingState.Due <= utcNow)
            .ToArray();

        var dueReviewCount = dueReviewCandidates.Length;
        var overdueCount = dueReviewCandidates.Count(candidate =>
            candidate.SchedulingState.Due < startOfUtcDay);

        var allEligibleNewCandidates = context.Candidates
            .Where(candidate =>
                candidate.IsActive &&
                candidate.SchedulingState.State == SchedulingCardState.New &&
                candidate.SchedulingState.LastReview is null &&
                !context.NewItemsPresentedToday.Contains(candidate.Id))
            .ToArray();

        var dueNewCandidates = allEligibleNewCandidates
            .Where(candidate => candidate.SchedulingState.Due <= utcNow)
            .ToArray();
        var upcomingNewCount = allEligibleNewCandidates.Length - dueNewCandidates.Length;

        var selectableNewCandidates = ReviewSelectionPolicy.SelectNewCandidates(
            context,
            utcNow,
            preferences.MaximumNewItemsPerUtcDay);
        var selectableNewCount = selectableNewCandidates.Count;
        var cappedNewCount = Math.Max(0, dueNewCandidates.Length - selectableNewCount);

        var sessionBudget = ReviewSelectionPolicy.ComputeSessionItemBudget(preferences.TargetDurationMinutes);
        var maxDueForSession = Math.Min(preferences.MaximumDueItemsPerSession, sessionBudget);
        var selectedDueCount = Math.Min(dueReviewCount, maxDueForSession);
        var selectedNewCount = Math.Min(selectableNewCount, Math.Max(0, sessionBudget - selectedDueCount));
        var estimatedSessionLimit = selectedDueCount + selectedNewCount;
        var totalDueCount = dueReviewCount + selectableNewCount;
        var remainingBacklog = Math.Max(0, totalDueCount - estimatedSessionLimit);

        var activeDueCandidates = dueReviewCandidates.Concat(selectableNewCandidates).ToArray();
        DateTimeOffset? latestDueAt = activeDueCandidates.Length > 0
            ? activeDueCandidates.Max(candidate => candidate.SchedulingState.Due).ToUniversalTime()
            : null;
        var topics = activeDueCandidates
            .SelectMany(candidate => (candidate.Concepts ?? [])
                .Select(concept => (Concept: concept, Candidate: candidate)))
            .GroupBy(entry => entry.Concept.ConceptId)
            .Select(group =>
            {
                var first = group.First();
                var subject = group
                    .Select(entry => entry.Candidate.Subject)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                var topic = group
                    .Select(entry => entry.Candidate.Topic)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                var items = group.Select(entry => entry.Candidate).DistinctBy(c => c.Id).ToArray();
                var reviewedRetrievabilities = items
                    .Where(item =>
                        item.SchedulingState.State != SchedulingCardState.New &&
                        item.SchedulingState.Stability is not null &&
                        item.SchedulingState.LastReview is not null)
                    .Select(item => schedulingEngine.GetRetrievability(item.SchedulingState, utcNow))
                    .ToArray();

                return new DueTopicSummary(
                    group.Key,
                    first.Concept.Name,
                    subject,
                    topic,
                    items.Length,
                    items.Count(item =>
                        item.SchedulingState.State != SchedulingCardState.New &&
                        item.SchedulingState.Due < startOfUtcDay),
                    items.Count(item =>
                        item.SchedulingState.State == SchedulingCardState.New &&
                        item.SchedulingState.LastReview is null),
                    items.Min(item => item.SchedulingState.Due),
                    reviewedRetrievabilities.Length > 0 ? reviewedRetrievabilities.Min() : null);
            })
            .OrderBy(topic => topic.LowestRetrievability ?? 0.0)
            .ThenBy(topic => topic.EarliestDueAt)
            .ThenBy(topic => topic.ConceptName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(topic => topic.ConceptId)
            .ToArray();

        DateTimeOffset? nextDueAt = context.Candidates
            .Where(candidate => candidate.IsActive && candidate.SchedulingState.Due > utcNow)
            .Select(candidate => (DateTimeOffset?)candidate.SchedulingState.Due.ToUniversalTime())
            .Min();

        var summary = new DueReviewsSummary(
            totalDueCount,
            overdueCount,
            selectableNewCount,
            estimatedSessionLimit,
            remainingBacklog,
            topics,
            upcomingNewCount,
            cappedNewCount,
            nextDueAt);

        return (summary, latestDueAt);
    }

    public async Task<ReviewSession?> StartOrResumeDailyAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? conceptId = null,
        bool includeEarlyNew = false)
    {
        if (conceptId == Guid.Empty)
        {
            throw new ArgumentException("Concept ID cannot be empty.", nameof(conceptId));
        }

        var preferences = await GetPreferencesAsync(cancellationToken);
        return await repository.StartOrResumeAsync(
            currentUser.Subject,
            now,
            context => selectionPolicy.Select(
                context,
                now,
                preferences.MaximumDueItemsPerSession,
                preferences.MaximumNewItemsPerUtcDay,
                preferences.TargetDurationMinutes,
                conceptId,
                includeEarlyNew),
            cancellationToken,
            new ReviewSessionLaunchScope(conceptId, includeEarlyNew));
    }

    public async Task<ReviewSessionSnapshot?> StartOrResumeDailySnapshotAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? conceptId = null,
        bool includeEarlyNew = false)
    {
        var session = await StartOrResumeDailyAsync(now, cancellationToken, conceptId, includeEarlyNew);
        return session is null
            ? null
            : await BuildSnapshotAsync(session, now, lastConfirmedSchedule: null, cancellationToken);
    }

    public Task<ReviewSession?> EndAsync(
        Guid sessionId,
        DateTimeOffset endedAt,
        CancellationToken cancellationToken) =>
        repository.EndAsync(sessionId, currentUser.Subject, endedAt, cancellationToken);

    public async Task<ReviewSessionSnapshot?> EndSnapshotAsync(
        Guid sessionId,
        DateTimeOffset endedAt,
        CancellationToken cancellationToken)
    {
        var session = await EndAsync(sessionId, endedAt, cancellationToken);
        return session is null
            ? null
            : await BuildSnapshotAsync(session, endedAt, lastConfirmedSchedule: null, cancellationToken);
    }

    public Task<ReviewSession?> GetAsync(Guid sessionId, CancellationToken cancellationToken) =>
        repository.GetByIdAndUserAsync(sessionId, currentUser.Subject, cancellationToken);

    public async Task<ReviewSessionSnapshot?> GetSessionSnapshotAsync(
        Guid sessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var session = await GetAsync(sessionId, cancellationToken);
        return session is null
            ? null
            : await BuildSnapshotAsync(session, now, lastConfirmedSchedule: null, cancellationToken);
    }

    public async Task<ReviewSession?> SubmitAnswerAsync(
        Guid sessionId,
        Guid sessionItemId,
        string answer,
        bool isFollowUp,
        CancellationToken cancellationToken)
    {
        ValidateAnswer(answer);
        var context = await repository.GetCurrentAnswerContextAsync(
            sessionId,
            currentUser.Subject,
            cancellationToken);
        if (context is null)
        {
            return null;
        }

        if (context.SessionItemId != sessionItemId ||
            context.CompletedAt is not null ||
            context.SessionCompletedAt is not null)
        {
            throw new ReviewSessionConflictException();
        }

        var previousEvaluation = Deserialize(context.EvaluationJson);
        var followUpQuestion = AnswerEvaluationFollowUpFormatter.Format(previousEvaluation);
        var priorTurns = DeserializeTurns(context.FollowUpTurnsJson, context.FollowUpAnswer);
        if (!isFollowUp && context.Answer is not null)
        {
            if (context.Answer != answer || priorTurns.Count > 0)
            {
                throw new ReviewSessionConflictException();
            }

            return await GetAsync(sessionId, cancellationToken);
        }

        if (isFollowUp && context.Answer is null)
        {
            throw new ReviewSessionConflictException();
        }

        if (isFollowUp &&
            followUpQuestion is null &&
            priorTurns.Count > 0 &&
            priorTurns[^1].Answer == answer)
        {
            return await GetAsync(sessionId, cancellationToken);
        }

        if (isFollowUp &&
            (followUpQuestion is null || priorTurns.Count >= ReviewSessionItem.MaxFollowUpTurns))
        {
            throw new ReviewSessionConflictException();
        }

        var updatedTurns = isFollowUp
            ? priorTurns.Append(new ReviewFollowUpTurn(followUpQuestion!, answer)).ToArray()
            : priorTurns;
        var allowFollowUp = updatedTurns.Count < ReviewSessionItem.MaxFollowUpTurns;

        var input = new AnswerEvaluationInput(
            context.Prompt,
            isFollowUp ? context.Answer! : answer,
            context.ReferenceAnswer,
            context.EvaluationRubric,
            context.SourceEvidence,
            isFollowUp ? followUpQuestion : null,
            isFollowUp ? answer : null,
            isFollowUp && priorTurns.Count > 0 ? priorTurns : null);
        await providerConsent.EnsureGrantedAsync(cancellationToken);
        var evaluated = await answerEvaluator.EvaluateAsync(
            input,
            allowFollowUp,
            cancellationToken);
        var result = evaluationValidator.Validate(evaluated, input, allowFollowUp);
        var updatedTurnsJson = updatedTurns.Count > 0
            ? JsonSerializer.Serialize(updatedTurns, JsonOptions)
            : null;
        var saved = await repository.SaveEvaluationAsync(
            sessionId,
            currentUser.Subject,
            sessionItemId,
            isFollowUp ? context.Answer! : answer,
            isFollowUp ? answer : null,
            JsonSerializer.Serialize(result, JsonOptions),
            cancellationToken,
            updatedTurnsJson,
            context.FollowUpTurnsJson,
            context.FollowUpAnswer);
        if (!saved)
        {
            var latest = await repository.GetCurrentAnswerContextAsync(
                sessionId,
                currentUser.Subject,
                cancellationToken);
            if (latest?.SessionItemId != sessionItemId ||
                latest.SessionCompletedAt is not null ||
                latest.Answer != (isFollowUp ? context.Answer : answer) ||
                (isFollowUp && latest.FollowUpAnswer != answer))
            {
                throw new ReviewSessionConflictException();
            }
        }

        return await GetAsync(sessionId, cancellationToken);
    }

    public async Task<ReviewSessionSnapshot?> SubmitAnswerSnapshotAsync(
        Guid sessionId,
        Guid sessionItemId,
        string answer,
        bool isFollowUp,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var session = await SubmitAnswerAsync(
            sessionId,
            sessionItemId,
            answer,
            isFollowUp,
            cancellationToken);
        return session is null
            ? null
            : await BuildSnapshotAsync(session, now, lastConfirmedSchedule: null, cancellationToken);
    }

    public async Task<ReviewConfirmationResult> ConfirmRatingAsync(
        Guid sessionId,
        Guid sessionItemId,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(rating))
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        var preferences = await GetPreferencesAsync(cancellationToken);
        return await repository.ConfirmCurrentItemAsync(
            sessionId,
            currentUser.Subject,
            sessionItemId,
            rating,
            reviewedAt,
            state => schedulingEngine.Review(state, rating, reviewedAt, preferences.DesiredRetention),
            cancellationToken);
    }

    public async Task<ReviewConfirmationSessionResult> ConfirmRatingWithDetailsAsync(
        Guid sessionId,
        Guid sessionItemId,
        SchedulingRating rating,
        DateTimeOffset reviewedAt,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(rating))
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        var utcReviewedAt = reviewedAt.ToUniversalTime();
        var preferences = await GetPreferencesAsync(cancellationToken);
        var outcome = await repository.ConfirmCurrentItemDetailedAsync(
            sessionId,
            currentUser.Subject,
            sessionItemId,
            rating,
            utcReviewedAt,
            state => schedulingEngine.Review(state, rating, utcReviewedAt, preferences.DesiredRetention),
            cancellationToken);

        if (outcome.Result is not (ReviewConfirmationResult.Confirmed or ReviewConfirmationResult.AlreadyConfirmed))
        {
            return new ReviewConfirmationSessionResult(outcome.Result, null);
        }

        var session = await GetAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return new ReviewConfirmationSessionResult(ReviewConfirmationResult.NotFound, null);
        }

        var confirmedSchedule = outcome.ResultingState is null
            ? null
            : new ReviewConfirmedSchedule(
                outcome.ResultingState,
                rating,
                outcome.ResultingState.LastReview?.ToUniversalTime() ?? utcReviewedAt);

        var snapshot = await BuildSnapshotAsync(session, utcReviewedAt, confirmedSchedule, cancellationToken);
        return new ReviewConfirmationSessionResult(outcome.Result, snapshot);
    }

    public Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(
        int limit,
        CancellationToken cancellationToken) =>
        repository.GetHistoryAsync(currentUser.Subject, Math.Clamp(limit, 1, 50), cancellationToken);

    private async Task<ReviewSessionSnapshot> BuildSnapshotAsync(
        ReviewSession session,
        DateTimeOffset now,
        ReviewConfirmedSchedule? lastConfirmedSchedule,
        CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();
        var preferences = await GetPreferencesAsync(cancellationToken);
        var context = await repository.GetSelectionContextAsync(currentUser.Subject, utcNow, cancellationToken);
        var remainingDueCount = BuildDueSummary(context, preferences, utcNow, schedulingEngine).TotalDueCount;

        var orderedItems = session.Items.OrderBy(item => item.Order).ToArray();
        var current = session.CompletedAt is null &&
                      session.CurrentItemIndex >= 0 &&
                      session.CurrentItemIndex < orderedItems.Length
            ? orderedItems[session.CurrentItemIndex]
            : null;

        ReviewSessionCurrentItemSchedule? currentSchedule = null;
        if (current is not null)
        {
            var state = context.Candidates
                .FirstOrDefault(candidate => candidate.Id == current.RetrievalItemId)?.SchedulingState
                ?? await repository.GetSchedulingStateAsync(current.RetrievalItemId, currentUser.Subject, cancellationToken);

            if (state is not null)
            {
                double? retrievability = state.State != SchedulingCardState.New &&
                                         state.Stability is not null &&
                                         state.LastReview is not null
                    ? schedulingEngine.GetRetrievability(state, utcNow)
                    : null;
                var previewStates = schedulingEngine.PreviewRatings(state, utcNow, preferences.DesiredRetention);
                var previews = new Dictionary<SchedulingRating, ReviewRatingPreview>(4);
                foreach (var ratingOption in Enum.GetValues<SchedulingRating>())
                {
                    var previewState = previewStates[ratingOption];
                    var nextDueAt = previewState.Due.ToUniversalTime();
                    var interval = nextDueAt - utcNow;
                    previews[ratingOption] = new ReviewRatingPreview(
                        nextDueAt,
                        Math.Max(0, interval.TotalDays),
                        Math.Max(0, interval.TotalHours));
                }

                currentSchedule = new ReviewSessionCurrentItemSchedule(state, retrievability, previews);
            }
        }

        return new ReviewSessionSnapshot(
            session,
            currentSchedule,
            lastConfirmedSchedule,
            remainingDueCount);
    }

    private static AnswerEvaluationResult? Deserialize(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<AnswerEvaluationResult>(json, JsonOptions);

    private static IReadOnlyList<ReviewFollowUpTurn> DeserializeTurns(
        string? turnsJson,
        string? legacyFollowUpAnswer)
    {
        if (!string.IsNullOrWhiteSpace(turnsJson))
        {
            return JsonSerializer.Deserialize<ReviewFollowUpTurn[]>(turnsJson, JsonOptions) ?? [];
        }

        return string.IsNullOrWhiteSpace(legacyFollowUpAnswer)
            ? []
            : [new ReviewFollowUpTurn(string.Empty, legacyFollowUpAnswer)];
    }

    private static void ValidateAnswer(string answer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(answer);
        if (answer.Length > PersonalLearning.Domain.ReviewSessions.ReviewSessionItem.MaximumAnswerLength)
        {
            throw new ArgumentException("The answer is too long.", nameof(answer));
        }
    }

    private Task<ReviewPreferencesRecord> GetPreferencesAsync(CancellationToken cancellationToken) =>
        preferencesService.GetAsync(cancellationToken);
}

public sealed record ReviewRatingPreview(
    DateTimeOffset NextDueAt,
    double IntervalDays,
    double IntervalHours);

public sealed record ReviewSessionCurrentItemSchedule(
    SchedulingState State,
    double? Retrievability,
    IReadOnlyDictionary<SchedulingRating, ReviewRatingPreview> RatingPreviews);

public sealed record ReviewConfirmedSchedule(
    SchedulingState State,
    SchedulingRating Rating,
    DateTimeOffset ReviewedAt);

public sealed record ReviewSessionSnapshot(
    ReviewSession Session,
    ReviewSessionCurrentItemSchedule? CurrentItemSchedule,
    ReviewConfirmedSchedule? LastConfirmedSchedule,
    int RemainingDueCount);

public sealed record ReviewConfirmationSessionResult(
    ReviewConfirmationResult Result,
    ReviewSessionSnapshot? Snapshot);
