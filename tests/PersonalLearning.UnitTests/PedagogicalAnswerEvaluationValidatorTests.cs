using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;

namespace PersonalLearning.UnitTests;

public sealed class PedagogicalAnswerEvaluationValidatorTests
{
    private readonly PedagogicalAnswerEvaluationValidator _validator = new();
    private readonly AnswerEvaluationInput _input = new(
        "What is a neural network?",
        "It memorizes exact examples to predict outputs.",
        "A neural network is a model that learns patterns.",
        "Award credit for explaining that it learns patterns.",
        ["A neural network learns patterns from examples."]);

    [Fact]
    public void AcceptsNaturalPedagogicalFeedbackFindingsAndFollowUpQuestionGroundedInVerbatimEvidence()
    {
        var result = ValidResult() with
        {
            Omissions =
            [
                new AnswerEvaluationFinding(
                    "Explain that the network generalizes patterns rather than memorizing rows.",
                    "A neural network learns patterns from examples.")
            ],
            Misconceptions =
            [
                new AnswerEvaluationFinding(
                    "Neural networks extract generalizable patterns instead of storing exact examples.",
                    "A neural network learns patterns from examples.",
                    "It memorizes exact examples")
            ],
            FollowUpEvidence = "A neural network learns patterns from examples.",
            FollowUpPurposeful = true,
            FollowUpQuestion = "How does learning patterns differ from memorizing exact examples?"
        };

        var validated = _validator.Validate(result, _input, allowFollowUp: true);

        Assert.Same(result, validated);
        Assert.Equal(
            "How does learning patterns differ from memorizing exact examples?",
            AnswerEvaluationFollowUpFormatter.Format(validated));
        Assert.Equal(
            "Good start, though it learns general patterns rather than memorizing exact examples.",
            AnswerEvaluationFeedbackFormatter.FormatFeedback(validated));
    }

    [Fact]
    public void RejectsFollowUpQuestionWhenAllowFollowUpIsFalse()
    {
        var result = ValidResult() with
        {
            FollowUpEvidence = "A neural network learns patterns from examples.",
            FollowUpPurposeful = true,
            FollowUpQuestion = "Why does pattern learning generalize?"
        };

        Assert.Throws<InvalidAnswerEvaluationException>(() =>
            _validator.Validate(result, _input, allowFollowUp: false));
    }

    [Fact]
    public void RejectsPurposefulFollowUpWithoutFollowUpQuestionInV13()
    {
        var result = ValidResult() with
        {
            FollowUpEvidence = "A neural network learns patterns from examples.",
            FollowUpPurposeful = true,
            FollowUpQuestion = null
        };

        Assert.Throws<InvalidAnswerEvaluationException>(() =>
            _validator.Validate(result, _input, allowFollowUp: true));
    }

    [Fact]
    public void RejectsUngroundedEvidenceUsed()
    {
        var result = ValidResult() with
        {
            EvidenceUsed = ["Outside ungrounded claim."]
        };

        var exception = Assert.Throws<InvalidAnswerEvaluationException>(() =>
            _validator.Validate(result, _input, allowFollowUp: true));

        Assert.Equal(AnswerEvaluationValidationFailure.UnsupportedFactualClaim, exception.Failure);
    }

    [Fact]
    public void RejectsMisconceptionWithNonVerbatimLearnerAnswerQuote()
    {
        var result = ValidResult() with
        {
            Misconceptions =
            [
                new AnswerEvaluationFinding(
                    "It learns patterns.",
                    "A neural network learns patterns from examples.",
                    "This quote was not in the learner answer.")
            ]
        };

        Assert.Throws<InvalidAnswerEvaluationException>(() =>
            _validator.Validate(result, _input, allowFollowUp: true));
    }

    private static AnswerEvaluationResult ValidResult() =>
        new(
            PedagogicalAnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.PartiallyCorrect,
            [],
            [],
            ["A neural network learns patterns from examples."],
            "Good start, though it learns general patterns rather than memorizing exact examples.",
            SchedulingRating.Hard,
            0.85,
            null,
            false,
            AnswerCompleteness.Partial,
            ConceptualUnderstanding.Partial,
            AnswerRelevance.Relevant,
            null);
}
