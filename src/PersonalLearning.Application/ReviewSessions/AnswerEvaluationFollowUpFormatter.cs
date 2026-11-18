namespace PersonalLearning.Application.ReviewSessions;

public static class AnswerEvaluationFollowUpFormatter
{
    private const string PreviousContractVersion = "1.1";

    public static string? Format(AnswerEvaluationResult? evaluation)
    {
        if (evaluation is null ||
            (evaluation.ContractVersion != AnswerEvaluationValidator.CurrentContractVersion &&
             evaluation.ContractVersion != PreviousContractVersion) ||
            !evaluation.FollowUpPurposeful ||
            string.IsNullOrWhiteSpace(evaluation.FollowUpEvidence) ||
            evaluation.FollowUpEvidence.Length > 400 ||
            evaluation.EvidenceUsed is null ||
            !evaluation.EvidenceUsed.Contains(evaluation.FollowUpEvidence, StringComparer.Ordinal))
        {
            return null;
        }

        return $"How does this approved evidence relate to your answer: “{evaluation.FollowUpEvidence}”?";
    }
}
