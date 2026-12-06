namespace PersonalLearning.Application.ReviewSessions;

public static class AnswerEvaluationFollowUpFormatter
{
    private const string LegacyVersion11 = "1.1";
    private const string LegacyVersion12 = "1.2";

    public static string? Format(AnswerEvaluationResult? evaluation)
    {
        if (evaluation is null ||
            (evaluation.ContractVersion != PedagogicalAnswerEvaluationValidator.CurrentContractVersion &&
             evaluation.ContractVersion != AnswerEvaluationValidator.CurrentContractVersion &&
             evaluation.ContractVersion != LegacyVersion11) ||
            !evaluation.FollowUpPurposeful ||
            string.IsNullOrWhiteSpace(evaluation.FollowUpEvidence) ||
            evaluation.FollowUpEvidence.Length > 400 ||
            evaluation.EvidenceUsed is null ||
            !evaluation.EvidenceUsed.Contains(evaluation.FollowUpEvidence, StringComparer.Ordinal))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(evaluation.FollowUpQuestion) &&
            evaluation.FollowUpQuestion.Length <= PedagogicalAnswerEvaluationValidator.MaximumFollowUpQuestionLength)
        {
            return evaluation.FollowUpQuestion;
        }

        return evaluation.ContractVersion is LegacyVersion11 or LegacyVersion12
            ? $"How does this approved evidence relate to your answer: “{evaluation.FollowUpEvidence}”?"
            : null;
    }
}
