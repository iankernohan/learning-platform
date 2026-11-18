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
    public void AcceptsMisconceptionQuoteOnlyWhenCorrectionHasApprovedEvidence()
    {
        var input = _input with { Answer = "A neural network memorizes exact examples." };
        var result = ValidResult() with
        {
            Correctness = AnswerCorrectness.Incorrect,
            Misconceptions =
            [
                new AnswerEvaluationFinding(
                    "learns patterns from examples",
                    "A neural network learns patterns from examples.",
                    input.Answer)
            ],
            EvidenceUsed = ["A neural network learns patterns from examples."],
            Feedback = "A neural network learns patterns from examples."
        };

        var validated = _validator.Validate(result, input, allowFollowUp: true);

        Assert.Equal(input.Answer, Assert.Single(validated.Misconceptions).LearnerAnswerQuote);
    }

    [Fact]
    public void RejectsLearnerAnswerQuoteAsTheOnlyFactualEvidence()
    {
        const string answerQuote = "A neural network memorizes exact examples.";
        var input = _input with { Answer = answerQuote };
        var result = ValidResult() with
        {
            EvidenceUsed = [answerQuote],
            Feedback = answerQuote,
            Misconceptions =
            [
                new AnswerEvaluationFinding(
                    answerQuote,
                    answerQuote,
                    answerQuote)
            ]
        };

        var exception = Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, input, allowFollowUp: true));

        Assert.Equal(AnswerEvaluationValidationFailure.UnsupportedFactualClaim, exception.Failure);
        Assert.DoesNotContain(answerQuote, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsMisconceptionQuoteNotPresentInTheLearnerAnswer()
    {
        var result = ValidResult() with
        {
            Misconceptions =
            [
                new AnswerEvaluationFinding(
                    "learns patterns from examples",
                    "A neural network learns patterns from examples.",
                    "A quote not in the submitted answer.")
            ]
        };

        var exception = Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));

        Assert.Equal(AnswerEvaluationValidationFailure.ContractViolation, exception.Failure);
    }

    [Fact]
    public void RejectsEmptyMisconceptionQuote()
    {
        var result = ValidResult() with
        {
            Misconceptions =
            [
                new AnswerEvaluationFinding(
                    "learns patterns from examples",
                    "A neural network learns patterns from examples.",
                    string.Empty)
            ]
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsMissingEvaluationDimension()
    {
        var result = ValidResult() with { Relevance = null };

        var exception = Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));

        Assert.Equal(AnswerEvaluationValidationFailure.ContractViolation, exception.Failure);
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
        var result = ValidResult() with
        {
            FollowUpEvidence = "A neural network learns patterns from examples.",
            FollowUpPurposeful = true
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: false));
    }

    [Fact]
    public void RejectsFollowUpThatIsNotMarkedPurposeful()
    {
        var result = ValidResult() with { FollowUpEvidence = "A neural network learns patterns from examples." };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsUngroundedQuestionEvenWithValidEvidence()
    {
        var result = ValidResult() with
        {
            FollowUpEvidence = "Why are neural networks conscious?",
            FollowUpPurposeful = true
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsUngroundedFollowUpEvenWhenListedAsEvidenceUsed()
    {
        var result = ValidResult() with
        {
            EvidenceUsed = ["A neural network learns patterns from examples.", "Why are neural networks conscious?"],
            FollowUpEvidence = "Why are neural networks conscious?",
            FollowUpPurposeful = true
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsFollowUpEvidenceNotIncludedInEvidenceUsed()
    {
        var result = ValidResult() with
        {
            FollowUpEvidence = "learns patterns from examples",
            FollowUpPurposeful = true
        };

        Assert.Throws<InvalidAnswerEvaluationException>(
            () => _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void AcceptsEvidenceAndRendersDeterministicFollowUp()
    {
        var result = ValidResult() with
        {
            FollowUpEvidence = "A neural network learns patterns from examples.",
            FollowUpPurposeful = true
        };

        var validated = _validator.Validate(result, _input, allowFollowUp: true);

        Assert.Equal(
            "How does this approved evidence relate to your answer: “A neural network learns patterns from examples.”?",
            AnswerEvaluationFollowUpFormatter.Format(validated));
        Assert.Null(AnswerEvaluationFollowUpFormatter.Format(validated with { ContractVersion = "1.0" }));
        Assert.NotNull(AnswerEvaluationFollowUpFormatter.Format(validated with { ContractVersion = "1.1" }));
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
            false,
            AnswerCompleteness.Partial,
            ConceptualUnderstanding.Partial,
            AnswerRelevance.Relevant);
}
