namespace PersonalLearning.Application.ReviewSessions;

public static class AnswerEvaluationFeedbackFormatter
{
    public static string FormatFeedback(AnswerEvaluationResult evaluation)
    {
        if (evaluation.ContractVersion == PedagogicalAnswerEvaluationValidator.CurrentContractVersion)
        {
            return evaluation.Feedback;
        }

        var feedback = evaluation.Correctness switch
        {
            AnswerCorrectness.Incorrect => "Your answer needs correction.",
            AnswerCorrectness.PartiallyCorrect => "Your answer is partly correct.",
            AnswerCorrectness.Correct => "Your answer is correct based on the approved material.",
            _ => throw new ArgumentOutOfRangeException(nameof(evaluation))
        };

        var guidance = new List<string>();
        guidance.AddRange(evaluation.Omissions.Select(finding =>
            $"Important point to include: “{finding.Description}”."));
        guidance.AddRange(evaluation.Misconceptions.Select(finding =>
        {
            var answerQuote = FormatLearnerAnswerQuote(finding);
            return answerQuote is null
                ? $"Review this misconception against the approved material: “{finding.Description}”."
                : $"{answerQuote} Review this misconception against the approved material: “{finding.Description}”.";
        }));
        if (guidance.Count == 0)
        {
            guidance.Add($"Compare your answer with this approved evidence: “{evaluation.EvidenceUsed[0]}”.");
        }

        return $"{feedback} {string.Join(" ", guidance)}";
    }

    public static IReadOnlyList<AnswerEvaluationFinding> FormatFindings(
        IReadOnlyList<AnswerEvaluationFinding> findings,
        string guidance,
        string? contractVersion = null)
    {
        if (contractVersion == PedagogicalAnswerEvaluationValidator.CurrentContractVersion)
        {
            return findings;
        }

        return findings
            .Select(finding =>
            {
                var answerQuote = FormatLearnerAnswerQuote(finding);
                return finding with
                {
                    Description = answerQuote is null
                        ? $"{guidance}: “{finding.Description}”."
                        : $"{guidance}: {answerQuote} “{finding.Description}”."
                };
            })
            .ToArray();
    }

    private static string? FormatLearnerAnswerQuote(AnswerEvaluationFinding finding) =>
        finding.LearnerAnswerQuote is null ? null : $"You wrote: “{finding.LearnerAnswerQuote}”.";
}
