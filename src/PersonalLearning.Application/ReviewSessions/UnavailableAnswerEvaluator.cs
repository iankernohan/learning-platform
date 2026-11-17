namespace PersonalLearning.Application.ReviewSessions;

public sealed class UnavailableAnswerEvaluator : IAnswerEvaluator
{
    public Task<AnswerEvaluationResult> EvaluateAsync(
        AnswerEvaluationInput input,
        CancellationToken cancellationToken) =>
        throw new AnswerEvaluationUnavailableException();
}

public sealed class AnswerEvaluationUnavailableException() :
    Exception("Answer evaluation is unavailable.");

public sealed class AnswerEvaluationProviderException(string code)
    : Exception("The configured answer evaluation provider request failed.")
{
    public string Code { get; } = code;
}

public sealed class InvalidAnswerEvaluationException() :
    Exception("The answer evaluation could not be validated.");

public sealed class ReviewSessionNotFoundException() :
    Exception("The review session was not found.");

public sealed class ReviewSessionConflictException() :
    Exception("The review item is no longer available for this action.");
