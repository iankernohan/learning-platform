using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;

public sealed class AnswerEvaluationFeedbackFormatterTests
{
    [Fact]
    public void RendersExplanatoryFeedbackFromCorrectnessAndGroundedFindings()
    {
        var omission = new AnswerEvaluationFinding(
            "learns patterns from examples",
            "A neural network learns patterns from examples.");
        var misconception = new AnswerEvaluationFinding(
            "network stores exact examples",
            "A neural network does not store exact examples.",
            "It memorizes exact examples.");
        var evaluation = new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.PartiallyCorrect,
            [omission],
            [misconception],
            [omission.Evidence, misconception.Evidence],
            omission.Evidence,
            SchedulingRating.Hard,
            0.8,
            null,
            false,
            AnswerCompleteness.Partial,
            ConceptualUnderstanding.Partial,
            AnswerRelevance.Relevant);

        var feedback = AnswerEvaluationFeedbackFormatter.FormatFeedback(evaluation);
        var formattedOmission = Assert.Single(AnswerEvaluationFeedbackFormatter.FormatFindings(
            evaluation.Omissions,
            "Important point to include"));
        var formattedMisconception = Assert.Single(AnswerEvaluationFeedbackFormatter.FormatFindings(
            evaluation.Misconceptions,
            "Review this misconception against the approved material"));

        Assert.Contains("Your answer is partly correct.", feedback, StringComparison.Ordinal);
        Assert.Contains("Important point to include:", feedback, StringComparison.Ordinal);
        Assert.Contains(omission.Description, feedback, StringComparison.Ordinal);
        Assert.Contains("Review this misconception against the approved material:", feedback, StringComparison.Ordinal);
        Assert.Contains("You wrote: “It memorizes exact examples.”", feedback, StringComparison.Ordinal);
        Assert.Contains(misconception.Description, feedback, StringComparison.Ordinal);
        Assert.StartsWith("Important point to include:", formattedOmission.Description, StringComparison.Ordinal);
        Assert.Equal(omission.Evidence, formattedOmission.Evidence);
        Assert.StartsWith(
            "Review this misconception against the approved material:",
            formattedMisconception.Description,
            StringComparison.Ordinal);
        Assert.Contains("You wrote: “It memorizes exact examples.”", formattedMisconception.Description, StringComparison.Ordinal);
        Assert.Equal(misconception.Evidence, formattedMisconception.Evidence);
    }

    [Fact]
    public void ExplainsCorrectAnswerByComparingItWithApprovedEvidence()
    {
        var evidence = "A neural network learns patterns from examples.";
        var evaluation = new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            AnswerCorrectness.Correct,
            [],
            [],
            [evidence],
            evidence,
            SchedulingRating.Good,
            0.9,
            null,
            false,
            AnswerCompleteness.Complete,
            ConceptualUnderstanding.Demonstrated,
            AnswerRelevance.Relevant);

        var feedback = AnswerEvaluationFeedbackFormatter.FormatFeedback(evaluation);

        Assert.Contains("Your answer is correct based on the approved material.", feedback, StringComparison.Ordinal);
        Assert.Contains("Compare your answer with this approved evidence:", feedback, StringComparison.Ordinal);
        Assert.Contains(evidence, feedback, StringComparison.Ordinal);
    }
}
