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
    AnswerEvaluationValidator evaluationValidator,
    ISchedulingEngine schedulingEngine)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<ReviewSession?> StartOrResumeDailyAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var preferences = await GetPreferencesAsync(cancellationToken);
        return await repository.StartOrResumeAsync(
            currentUser.Subject,
            now,
            context => selectionPolicy.Select(
                context,
                now,
                preferences.MaximumDueItemsPerSession,
                preferences.MaximumNewItemsPerUtcDay),
            cancellationToken);
    }

    public Task<ReviewSession?> GetAsync(Guid sessionId, CancellationToken cancellationToken) =>
        repository.GetByIdAndUserAsync(sessionId, currentUser.Subject, cancellationToken);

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
        if (!isFollowUp && context.Answer is not null)
        {
            if (context.Answer != answer)
            {
                throw new ReviewSessionConflictException();
            }

            return await GetAsync(sessionId, cancellationToken);
        }

        if (isFollowUp &&
            (followUpQuestion is null || context.Answer is null))
        {
            throw new ReviewSessionConflictException();
        }

        if (isFollowUp && context.FollowUpAnswer is not null)
        {
            if (context.FollowUpAnswer != answer)
            {
                throw new ReviewSessionConflictException();
            }

            return await GetAsync(sessionId, cancellationToken);
        }

        var input = new AnswerEvaluationInput(
            context.Prompt,
            isFollowUp ? context.Answer! : answer,
            context.ReferenceAnswer,
            context.EvaluationRubric,
            context.SourceEvidence,
            isFollowUp ? followUpQuestion : null,
            isFollowUp ? answer : null);
        await providerConsent.EnsureGrantedAsync(cancellationToken);
        var evaluated = await answerEvaluator.EvaluateAsync(
            input,
            allowFollowUp: !isFollowUp,
            cancellationToken);
        var result = evaluationValidator.Validate(evaluated, input, allowFollowUp: !isFollowUp);
        var saved = await repository.SaveEvaluationAsync(
            sessionId,
            currentUser.Subject,
            sessionItemId,
            isFollowUp ? context.Answer! : answer,
            isFollowUp ? answer : null,
            JsonSerializer.Serialize(result, JsonOptions),
            cancellationToken);
        if (!saved)
        {
            var latest = await repository.GetCurrentAnswerContextAsync(
                sessionId,
                currentUser.Subject,
                cancellationToken);
            if (latest?.SessionItemId != sessionItemId ||
                latest.Answer != (isFollowUp ? context.Answer : answer) ||
                (isFollowUp && latest.FollowUpAnswer != answer))
            {
                throw new ReviewSessionConflictException();
            }
        }

        return await GetAsync(sessionId, cancellationToken);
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

    public Task<IReadOnlyList<ReviewLog>> GetHistoryAsync(
        int limit,
        CancellationToken cancellationToken) =>
        repository.GetHistoryAsync(currentUser.Subject, Math.Clamp(limit, 1, 50), cancellationToken);

    private static AnswerEvaluationResult? Deserialize(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<AnswerEvaluationResult>(json, JsonOptions);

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
