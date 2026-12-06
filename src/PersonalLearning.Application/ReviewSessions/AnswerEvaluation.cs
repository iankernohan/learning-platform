using System.Text.Json.Serialization;
using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Application.ReviewSessions;

public enum AnswerCorrectness
{
    Incorrect,
    PartiallyCorrect,
    Correct
}

public enum AnswerCompleteness
{
    Complete,
    Partial,
    Incomplete
}

public enum ConceptualUnderstanding
{
    Demonstrated,
    Partial,
    NotDemonstrated,
    Misunderstood
}

public enum AnswerRelevance
{
    Relevant,
    PartiallyRelevant,
    Irrelevant
}

public sealed record ReviewFollowUpTurn(
    string Question,
    string Answer);

public sealed record AnswerEvaluationFinding(
    string Description,
    string Evidence,
    string? LearnerAnswerQuote = null);

public sealed record AnswerEvaluationResult(
    string ContractVersion,
    AnswerCorrectness Correctness,
    IReadOnlyList<AnswerEvaluationFinding> Omissions,
    IReadOnlyList<AnswerEvaluationFinding> Misconceptions,
    IReadOnlyList<string> EvidenceUsed,
    string Feedback,
    SchedulingRating SuggestedRating,
    double Confidence,
    string? FollowUpEvidence,
    bool FollowUpPurposeful,
    AnswerCompleteness? Completeness = null,
    ConceptualUnderstanding? ConceptualUnderstanding = null,
    AnswerRelevance? Relevance = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FollowUpQuestion = null);

public sealed record AnswerEvaluationInput(
    string Prompt,
    string Answer,
    string ReferenceAnswer,
    string EvaluationRubric,
    IReadOnlyList<string> SourceEvidence,
    string? FollowUpQuestion = null,
    string? FollowUpAnswer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<ReviewFollowUpTurn>? FollowUpHistory = null);

public interface IAnswerEvaluator
{
    Task<AnswerEvaluationResult> EvaluateAsync(
        AnswerEvaluationInput input,
        CancellationToken cancellationToken);

    Task<AnswerEvaluationResult> EvaluateAsync(
        AnswerEvaluationInput input,
        bool allowFollowUp,
        CancellationToken cancellationToken) =>
        EvaluateAsync(input, cancellationToken);
}
