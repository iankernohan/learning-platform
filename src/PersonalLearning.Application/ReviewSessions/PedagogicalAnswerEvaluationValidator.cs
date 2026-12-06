namespace PersonalLearning.Application.ReviewSessions;

public sealed class PedagogicalAnswerEvaluationValidator
{
    public const string CurrentContractVersion = "1.3";
    public const int MaximumFindingsPerCategory = 5;
    public const int MaximumFollowUpQuestionLength = 500;

    public AnswerEvaluationResult Validate(
        AnswerEvaluationResult result,
        AnswerEvaluationInput input,
        bool allowFollowUp)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(input);

        if ((result.ContractVersion != CurrentContractVersion &&
             result.ContractVersion != AnswerEvaluationValidator.CurrentContractVersion) ||
            !Enum.IsDefined(result.Correctness) ||
            result.Completeness is null ||
            !Enum.IsDefined(result.Completeness.Value) ||
            result.ConceptualUnderstanding is null ||
            !Enum.IsDefined(result.ConceptualUnderstanding.Value) ||
            result.Relevance is null ||
            !Enum.IsDefined(result.Relevance.Value) ||
            !Enum.IsDefined(result.SuggestedRating) ||
            !double.IsFinite(result.Confidence) ||
            result.Confidence is < 0 or > 1 ||
            string.IsNullOrWhiteSpace(result.Feedback) ||
            result.Feedback.Length > 1_000 ||
            result.Omissions is null ||
            result.Misconceptions is null ||
            result.Omissions.Count > MaximumFindingsPerCategory ||
            result.Misconceptions.Count > MaximumFindingsPerCategory ||
            result.EvidenceUsed is null ||
            result.EvidenceUsed.Count is < 1 or > MaximumFindingsPerCategory ||
            (!allowFollowUp && (result.FollowUpEvidence is not null || result.FollowUpQuestion is not null || result.FollowUpPurposeful)) ||
            (!result.FollowUpPurposeful && (result.FollowUpEvidence is not null || result.FollowUpQuestion is not null)) ||
            (result.FollowUpPurposeful &&
             (string.IsNullOrWhiteSpace(result.FollowUpEvidence) ||
              result.FollowUpEvidence.Length > 400 ||
              !result.EvidenceUsed.Contains(result.FollowUpEvidence, StringComparer.Ordinal) ||
              (result.ContractVersion == CurrentContractVersion &&
               (string.IsNullOrWhiteSpace(result.FollowUpQuestion) ||
                result.FollowUpQuestion.Length > MaximumFollowUpQuestionLength)) ||
              (result.FollowUpQuestion is not null &&
               (string.IsNullOrWhiteSpace(result.FollowUpQuestion) ||
                result.FollowUpQuestion.Length > MaximumFollowUpQuestionLength)))) ||
            input.SourceEvidence is null ||
            input.SourceEvidence.Count == 0)
        {
            throw new InvalidAnswerEvaluationException();
        }

        if (result.EvidenceUsed.Any(evidence =>
                string.IsNullOrWhiteSpace(evidence) ||
                evidence.Length > 1_000))
        {
            throw new InvalidAnswerEvaluationException();
        }

        if (result.EvidenceUsed.Any(evidence => !IsGrounded(evidence, input)))
        {
            throw new InvalidAnswerEvaluationException(
                AnswerEvaluationValidationFailure.UnsupportedFactualClaim);
        }

        ValidateFindings(result.Omissions, input, requireLearnerAnswerQuote: false);
        ValidateFindings(result.Misconceptions, input, requireLearnerAnswerQuote: true);
        return result;
    }

    private static void ValidateFindings(
        IReadOnlyList<AnswerEvaluationFinding> findings,
        AnswerEvaluationInput input,
        bool requireLearnerAnswerQuote)
    {
        foreach (var finding in findings)
        {
            if (finding is null ||
                string.IsNullOrWhiteSpace(finding.Description) ||
                finding.Description.Length > 500 ||
                string.IsNullOrWhiteSpace(finding.Evidence) ||
                finding.Evidence.Length > 1_000 ||
                (requireLearnerAnswerQuote && finding.LearnerAnswerQuote is null) ||
                (finding.LearnerAnswerQuote is not null &&
                 (string.IsNullOrWhiteSpace(finding.LearnerAnswerQuote) ||
                  finding.LearnerAnswerQuote.Length > 1_000 ||
                  !GetCurrentAnswer(input).Contains(finding.LearnerAnswerQuote, StringComparison.Ordinal))))
            {
                throw new InvalidAnswerEvaluationException();
            }

            if (!IsGrounded(finding.Evidence, input))
            {
                throw new InvalidAnswerEvaluationException(
                    AnswerEvaluationValidationFailure.UnsupportedFactualClaim);
            }
        }
    }

    private static string GetCurrentAnswer(AnswerEvaluationInput input) =>
        input.FollowUpAnswer ?? input.Answer;

    private static bool IsGrounded(string evidence, AnswerEvaluationInput input) =>
        input.SourceEvidence.Any(source => source.Contains(evidence, StringComparison.Ordinal)) ||
        input.ReferenceAnswer.Contains(evidence, StringComparison.Ordinal) ||
        input.EvaluationRubric.Contains(evidence, StringComparison.Ordinal);
}
