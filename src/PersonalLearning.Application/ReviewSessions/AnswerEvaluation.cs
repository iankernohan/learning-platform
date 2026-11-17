using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.Application.ReviewSessions;

public enum AnswerCorrectness
{
    Incorrect,
    PartiallyCorrect,
    Correct
}

public sealed record AnswerEvaluationFinding(string Description, string Evidence);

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
    bool FollowUpPurposeful);

public sealed record AnswerEvaluationInput(
    string Prompt,
    string Answer,
    string ReferenceAnswer,
    string EvaluationRubric,
    IReadOnlyList<string> SourceEvidence,
    string? FollowUpQuestion = null,
    string? FollowUpAnswer = null);

public interface IAnswerEvaluator
{
    Task<AnswerEvaluationResult> EvaluateAsync(
        AnswerEvaluationInput input,
        CancellationToken cancellationToken);
}
