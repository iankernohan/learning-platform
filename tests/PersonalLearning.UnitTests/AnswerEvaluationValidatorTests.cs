using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;

public sealed class AnswerEvaluationValidatorTests
{
    private readonly AnswerEvaluationValidator _validator = new();
    private readonly AnswerEvaluationInput _input = new(
        "What is a neural network?",
        "A model that learns patterns.",
        "A neural network is a model that learns patterns.",
        "Award credit for explaining that it learns patterns.",
        ["A neural network learns patterns from examples."]);

    [Fact]
    public void AcceptsValidGroundedEvaluation()
    {
        var result = ValidResult();

        var validated = _validator.Validate(result, _input, allowFollowUp: true);

        Assert.Same(result, validated);
    }

    [Fact]
    public void RejectsFindingsNotGroundedInApprovedEvidence()
    {
        var result = ValidResult() with
        {
            Omissions = [new AnswerEvaluationFinding("A missing point.", "Unsupported evidence.")]
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsUnsupportedEvaluationEvidence()
    {
        var result = ValidResult() with { EvidenceUsed = ["Unsupported evidence."] };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsUnsupportedFeedbackEvenWhenItContainsAValidQuote()
    {
        var result = ValidResult() with
        {
            Feedback = "A neural network learns patterns from examples, therefore it is conscious."
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsUnsupportedFindingDescriptionEvenWhenFindingEvidenceIsValid()
    {
        var result = ValidResult() with
        {
            Omissions =
            [
                new AnswerEvaluationFinding(
                    "You omitted this because neural networks are conscious.",
                    "A neural network learns patterns from examples.")
            ]
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void RejectsInvalidConfidence(double confidence)
    {
        var result = ValidResult() with { Confidence = confidence };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsFollowUpWhenOneHasAlreadyBeenAsked()
    {
        var result = ValidResult() with { FollowUpQuestion = "How does it learn?" };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: false));
    }

    [Fact]
    public void RejectsFollowUpThatIsNotMarkedPurposeful()
    {
        var result = ValidResult() with { FollowUpQuestion = "How does it learn?" };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    private static AnswerEvaluationResult ValidResult() =>
        new(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.PartiallyCorrect,
            [new AnswerEvaluationFinding("learns patterns from examples", "learns patterns from examples")],
            [],
            ["A neural network learns patterns from examples."],
            "A neural network learns patterns from examples.",
            SchedulingRating.Good,
            0.9,
            null,
            false);
}
